import { inflateSync } from 'fflate'

let crcTable: Uint32Array | undefined

function crc32(bytes: Uint8Array): number {
  if (!crcTable) {
    crcTable = new Uint32Array(256)
    for (let i = 0; i < 256; i += 1) {
      let value = i
      for (let bit = 0; bit < 8; bit += 1) value = value & 1 ? 0xedb88320 ^ (value >>> 1) : value >>> 1
      crcTable[i] = value >>> 0
    }
  }
  let crc = 0xffffffff
  for (const byte of bytes) crc = crcTable[(crc ^ byte) & 0xff]! ^ (crc >>> 8)
  return (crc ^ 0xffffffff) >>> 0
}

/** TS 5.9 下 Uint8Array<ArrayBufferLike> 不能当 BlobPart，显式取 ArrayBuffer */
function asPart(bytes: Uint8Array): BlobPart {
  return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer
}

export interface ZipEntry {
  name: string
  method: number
  crc: number
  compSize: number
  uncompSize: number
  localOffset: number
  cdRaw: Uint8Array
}

export interface ApkIndex {
  file: Blob
  entries: ZipEntry[]
  byName: Map<string, ZipEntry>
  localEnd: number
  cdOffset: number
  cdSize: number
  eocdOffset: number
}

export interface ZipAddition {
  name: string
  data: Uint8Array
}

const u16 = (view: DataView, offset: number) => view.getUint16(offset, true)
const u32 = (view: DataView, offset: number) => view.getUint32(offset, true)

export async function indexApk(file: Blob): Promise<ApkIndex> {
  if (file.size < 22) throw new Error('文件太小，不是有效 APK')

  const tailStart = Math.max(0, file.size - (22 + 0xffff))
  const tail = new Uint8Array(await file.slice(tailStart, file.size).arrayBuffer())
  let eocd = -1
  for (let i = tail.length - 22; i >= 0; i -= 1) {
    if (u32(new DataView(tail.buffer, tail.byteOffset + i), 0) !== 0x06054b50) continue
    const commentLen = u16(new DataView(tail.buffer, tail.byteOffset + i), 20)
    if (i + 22 + commentLen === tail.length) {
      eocd = i
      break
    }
  }
  if (eocd < 0) throw new Error('找不到 ZIP EOCD，文件可能不是 APK 或已被破坏')

  const eocdView = new DataView(tail.buffer, tail.byteOffset + eocd)
  const total = u16(eocdView, 10)
  const cdSize = u32(eocdView, 12)
  const cdOffset = u32(eocdView, 16)
  if (cdSize === 0 || cdOffset === 0xffffffff || cdSize === 0xffffffff) {
    throw new Error('不支持 ZIP64 或空 APK，请换一个 APK')
  }
  if (cdOffset + cdSize > file.size) throw new Error('中央目录越界，APK 已损坏')

  const cd = new Uint8Array(await file.slice(cdOffset, cdOffset + cdSize).arrayBuffer())
  const entries: ZipEntry[] = []
  let p = 0
  for (let n = 0; n < total; n += 1) {
    if (p + 46 > cd.length || u32(new DataView(cd.buffer, cd.byteOffset + p), 0) !== 0x02014b50) {
      throw new Error('中央目录条目损坏')
    }
    const view = new DataView(cd.buffer, cd.byteOffset + p)
    const method = u16(view, 10)
    const crc = u32(view, 16)
    const compSize = u32(view, 20)
    const uncompSize = u32(view, 24)
    const nameLen = u16(view, 28)
    const extraLen = u16(view, 30)
    const commentLen = u16(view, 32)
    const localOffset = u32(view, 42)
    const end = p + 46 + nameLen + extraLen + commentLen
    if (end > cd.length) throw new Error('中央目录条目越界')
    const name = new TextDecoder().decode(cd.subarray(p + 46, p + 46 + nameLen))
    entries.push({ name, method, crc, compSize, uncompSize, localOffset, cdRaw: cd.slice(p, end) })
    p = end
  }

  const byName = new Map<string, ZipEntry>()
  for (const entry of entries) byName.set(entry.name, entry)

  // APK Signing Block 必须去掉，否则重签后旧 v2 签名会让安装器拒绝整个包
  let localEnd = cdOffset
  const magic = new TextEncoder().encode('APK Sig Block 42')
  if (cdOffset >= 24) {
    const tailMagic = new Uint8Array(await file.slice(cdOffset - 16, cdOffset).arrayBuffer())
    if (tailMagic.length === 16 && tailMagic.every((byte, i) => byte === magic[i])) {
      const sizeBytes = new Uint8Array(await file.slice(cdOffset - 24, cdOffset - 16).arrayBuffer())
      const blockSize = Number(new DataView(sizeBytes.buffer).getBigUint64(0, true))
      const blockStart = cdOffset - 8 - blockSize
      if (blockSize >= 24 && blockStart >= 0) localEnd = blockStart
    }
  }

  return { file, entries, byName, localEnd, cdOffset, cdSize, eocdOffset: tailStart + eocd }
}

export async function readEntry(index: ApkIndex, name: string): Promise<Uint8Array> {
  const entry = index.byName.get(name)
  if (!entry) throw new Error(`APK 里没有 ${name}`)
  const local = new Uint8Array(await index.file.slice(entry.localOffset, entry.localOffset + 30).arrayBuffer())
  const localView = new DataView(local.buffer, local.byteOffset)
  if (u32(localView, 0) !== 0x04034b50) throw new Error(`${name} 的本地头损坏`)
  const dataOffset = entry.localOffset + 30 + u16(localView, 26) + u16(localView, 28)
  const compressed = new Uint8Array(await index.file.slice(dataOffset, dataOffset + entry.compSize).arrayBuffer())
  if (compressed.byteLength !== entry.compSize) throw new Error(`${name} 数据被截断`)
  if (entry.method === 0) return compressed
  if (entry.method === 8) return inflateSync(compressed)
  throw new Error(`${name} 使用了不支持的压缩方式 ${entry.method}`)
}

/**
 * 新增条目也必须满足 installPackageLI 的对齐要求，否则 targetSdk 30+ 的机器直接拒绝安装：
 * 「resources.arsc ... must be stored uncompressed and aligned on a 4-byte boundary」。
 * .so 按 16KB 页对齐（Android 15 起要求，4KB 设备同样兼容）。
 */
const SO_ALIGN = 16384

function alignmentFor(name: string): number {
  return /^lib\/.*\.so$/.test(name) ? SO_ALIGN : 4
}

/** zip 的对齐填充走 extra field（0xD935），长度必须是 4 的倍数且 >= 4 才有位置写 id+size。 */
function paddingFor(offset: number, nameLen: number, align: number): number {
  const dataStart = offset + 30 + nameLen
  let pad = (align - (dataStart % align)) % align
  if (pad > 0 && pad < 4) pad += 4
  return pad
}

function extraField(pad: number): Uint8Array {
  if (pad === 0) return new Uint8Array(0)
  const extra = new Uint8Array(pad)
  const view = new DataView(extra.buffer)
  view.setUint16(0, 0xd935, true)
  view.setUint16(2, pad - 4, true)
  return extra
}

function localHeader(
  entry: ZipAddition,
  offset: number,
): { header: Uint8Array; nameBytes: Uint8Array; extra: Uint8Array } {
  const nameBytes = new TextEncoder().encode(entry.name)
  const pad = paddingFor(offset, nameBytes.byteLength, alignmentFor(entry.name))
  const extra = extraField(pad)
  const header = new Uint8Array(30)
  const view = new DataView(header.buffer)
  view.setUint32(0, 0x04034b50, true)
  view.setUint16(4, 20, true)
  view.setUint16(6, 0, true)
  view.setUint16(8, 0, true)
  view.setUint16(10, 0x2100, true)
  view.setUint16(12, 0x0021, true)
  view.setUint32(14, crc32(entry.data), true)
  view.setUint32(18, entry.data.byteLength, true)
  view.setUint32(22, entry.data.byteLength, true)
  view.setUint16(26, nameBytes.byteLength, true)
  view.setUint16(28, extra.byteLength, true)
  if (offset > 0xffffffff) throw new Error('APK 超过 4GB，需要 ZIP64 支持')
  return { header, nameBytes, extra }
}

function centralHeader(entry: ZipAddition, offset: number): Uint8Array {
  const nameBytes = new TextEncoder().encode(entry.name)
  const record = new Uint8Array(46 + nameBytes.byteLength)
  const view = new DataView(record.buffer)
  view.setUint32(0, 0x02014b50, true)
  view.setUint16(4, 20, true)
  view.setUint16(6, 20, true)
  view.setUint16(8, 0, true)
  view.setUint16(10, 0, true)
  view.setUint16(12, 0x2100, true)
  view.setUint16(14, 0x0021, true)
  view.setUint32(16, crc32(entry.data), true)
  view.setUint32(20, entry.data.byteLength, true)
  view.setUint32(24, entry.data.byteLength, true)
  view.setUint16(28, nameBytes.byteLength, true)
  view.setUint32(42, offset, true)
  record.set(nameBytes, 46)
  return record
}

/** 用 Blob 切片拼接，不解压/重压缩原有条目，不把 GB 级 APK 读进内存。 */
export function patchApk(
  index: ApkIndex,
  additions: ZipAddition[],
  options: { shouldDrop?: (name: string) => boolean; append?: boolean } = {},
): Blob {
  /**
   * 默认 prepend：注入条目写在所有原始条目**之前**（不只是中央目录之前）：
   * 注入 dex 定义了和游戏同名的 MainActivity / SoLoader，Android 的 classloader
   * 按 APK 里的 dex 顺序取第一个定义，放在末尾会被原类覆盖。
   * append=true：给签名库用，签名文件追加到末尾，保持注入条目的原有顺序。
   */
  const append = options.append === true
  const localParts: BlobPart[] = []
  const additionCentral: Uint8Array[] = []
  const originalCentral: Uint8Array[] = []
  let entryCount = 0
  let cursor = append ? index.localEnd : 0

  // 顺序对齐已知可用包：.so → 注入 dex → 标记文件 → 原始条目
  const ordered = [
    ...additions.filter((a) => a.name.startsWith('lib/')),
    ...additions.filter((a) => /^classes\d*\.dex$/.test(a.name)),
    ...additions.filter((a) => !a.name.startsWith('lib/') && !/^classes\d*\.dex$/.test(a.name)),
  ]
  for (const addition of ordered) {
    const { header, nameBytes, extra } = localHeader(addition, cursor)
    localParts.push(asPart(header), asPart(nameBytes), asPart(extra), asPart(addition.data))
    additionCentral.push(centralHeader(addition, cursor))
    cursor += header.byteLength + nameBytes.byteLength + extra.byteLength + addition.data.byteLength
    entryCount += 1
  }
  // 原始条目是整块 slice 平移的，它们的对齐 padding 记的是相对文件起点的绝对偏移 ——
  // 平移量必须是页大小的整数倍，否则几百个条目一起错位（安装直接拒绝）。
  const shift = append ? 0 : Math.ceil(cursor / SO_ALIGN) * SO_ALIGN
  if (shift > cursor) localParts.push(new Uint8Array(shift - cursor))

  for (const entry of index.entries) {
    if (index.byName.get(entry.name) !== entry) continue
    if (options.shouldDrop?.(entry.name)) continue
    const record = new Uint8Array(entry.cdRaw)
    new DataView(record.buffer).setUint32(42, entry.localOffset + shift, true)
    originalCentral.push(record)
    entryCount += 1
  }

  const central = append
    ? [...originalCentral, ...additionCentral]
    : [...additionCentral, ...originalCentral]
  const parts: BlobPart[] = append
    ? [index.file.slice(0, index.localEnd), ...localParts]
    : [...localParts, index.file.slice(0, index.localEnd)]

  const cdOffset = append ? cursor : shift + index.localEnd
  let cdSize = 0
  for (const record of central) {
    parts.push(asPart(record))
    cdSize += record.byteLength
  }

  const eocd = new Uint8Array(22)
  const view = new DataView(eocd.buffer)
  view.setUint32(0, 0x06054b50, true)
  view.setUint16(8, entryCount, true)
  view.setUint16(10, entryCount, true)
  view.setUint32(12, cdSize, true)
  view.setUint32(16, cdOffset, true)
  parts.push(asPart(eocd))
  return new Blob(parts, { type: 'application/vnd.android.package-archive' })
}
