/**
 * 生成共存包：改 AndroidManifest 里的 package 前缀 + resources.arsc 的 package name，
 * 其余条目原样保留。不依赖 MT 的手工操作，可脚本化复现。
 *
 * 用法（由 esbuild 打 cjs 后跑）：
 *   node repack-coexist.cjs <in.apk> <out.apk> <newPackage>
 */
import fs from 'node:fs'
import { indexApk, patchApk, readEntry } from '../src/drop-oreui/apkzip'
import { keyFromPem, signApkBlob } from '../src/drop-oreui/signer'
import { DEFAULT_CERTIFICATE_PEM, DEFAULT_PRIVATE_KEY_PEM } from '../src/drop-oreui/default-key'

const OLD = 'com.mojang.minecraftpe'

const u16 = (v: DataView, o: number) => v.getUint16(o, true)
const u32 = (v: DataView, o: number) => v.getUint32(o, true)


/* ---------------- AXML 字符串池 ---------------- */

interface Pool {
  utf8: boolean
  strings: string[]
  chunkStart: number
  chunkSize: number
  headerSize: number
  styleCount: number
  extraHeader: Uint8Array
}

function readPool(axml: Uint8Array, chunkStart: number): Pool {
  const view = new DataView(axml.buffer, axml.byteOffset, axml.byteLength)
  const headerSize = u16(view, chunkStart + 2)
  const chunkSize = u32(view, chunkStart + 4)
  const stringCount = u32(view, chunkStart + 8)
  const styleCount = u32(view, chunkStart + 12)
  const flags = u32(view, chunkStart + 16)
  const stringsStart = u32(view, chunkStart + 20)
  const utf8 = (flags & 0x100) !== 0

  const offsets = new Uint32Array(stringCount)
  for (let i = 0; i < stringCount; i += 1) {
    offsets[i] = u32(view, chunkStart + headerSize + i * 4)
  }

  const strings: string[] = []
  for (let i = 0; i < stringCount; i += 1) {
    let p = chunkStart + stringsStart + offsets[i]!
    if (utf8) {
      // ★ UTF-8 池的单条串是「两个长度前缀」：先是 UTF-16 字符数，再是 UTF-8 字节数。
      //   只跳一个前缀会把长度字节当成首字符（"com.mojang.minecraftp"），
      //   于是包名永远匹配不上 —— MT 管理器改过的 manifest 正是这种池。
      let chars = axml[p]!
      p += 1
      if (chars & 0x80) {
        chars = ((chars & 0x7f) << 8) | axml[p]!
        p += 1
      }
      let len = axml[p]!
      p += 1
      if (len & 0x80) {
        len = ((len & 0x7f) << 8) | axml[p]!
        p += 1
      }
      strings.push(Buffer.from(axml.subarray(p, p + len)).toString('utf8'))
    } else {
      let len = u16(view, p)
      p += 2
      if (len & 0x8000) {
        len = ((len & 0x7fff) << 16) | u16(view, p)
        p += 2
      }
      let s = ''
      for (let k = 0; k < len; k += 1) s += String.fromCharCode(u16(view, p + k * 2))
      strings.push(s)
    }
  }

  const extraHeader = axml.slice(chunkStart + 28, chunkStart + headerSize)
  return { utf8, strings, chunkStart, chunkSize, headerSize, styleCount, extraHeader }
}

function buildPool(pool: Pool): Uint8Array {
  const { utf8, strings } = pool
  const encoded: Uint8Array[] = []
  const offsets: number[] = []
  let cursor = 0
  for (const s of strings) {
    offsets.push(cursor)
    let bytes: Uint8Array
    if (utf8) {
      const body = Buffer.from(s, 'utf8')
      const len = body.byteLength
      const chars = s.length
      const vlen = (n: number) => (n < 0x80 ? Buffer.from([n]) : Buffer.from([(n >> 8) | 0x80, n & 0xff]))
      const prefix = Buffer.concat([vlen(chars), vlen(len)])
      bytes = new Uint8Array(prefix.byteLength + len + 1)
      bytes.set(prefix, 0)
      bytes.set(body, prefix.byteLength)
      bytes[bytes.byteLength - 1] = 0
    } else {
      const len = s.length
      const need2 = len >= 0x8000
      bytes = new Uint8Array((need2 ? 4 : 2) + len * 2 + 2)
      const view = new DataView(bytes.buffer)
      if (need2) {
        view.setUint16(0, (len >> 16) | 0x8000, true)
        view.setUint16(2, len & 0xffff, true)
      } else {
        view.setUint16(0, len, true)
      }
      for (let k = 0; k < len; k += 1) view.setUint16((need2 ? 4 : 2) + k * 2, s.charCodeAt(k), true)
    }
    encoded.push(bytes)
    cursor += bytes.byteLength
  }

  const headerSize = 28 + pool.extraHeader.byteLength
  const dataStart = headerSize + strings.length * 4 + pool.styleCount * 4
  let dataSize = 0
  for (const b of encoded) dataSize += b.byteLength
  // chunk 必须落在 4 字节边界上，否则 aapt2 / ResXMLTree 直接拒绝解析
  const raw = dataStart + dataSize
  const total = Math.ceil(raw / 4) * 4
  const out = new Uint8Array(total)
  const view = new DataView(out.buffer)

  view.setUint16(0, 0x0001, true)
  view.setUint16(2, headerSize, true)
  view.setUint32(4, total, true)
  view.setUint32(8, strings.length, true)
  view.setUint32(12, pool.styleCount, true)
  view.setUint32(16, pool.utf8 ? 0x100 : 0x000, true)
  view.setUint32(20, dataStart, true)
  view.setUint32(24, 0, true)
  out.set(pool.extraHeader, 28)
  for (let i = 0; i < offsets.length; i += 1) view.setUint32(headerSize + i * 4, offsets[i]!, true)

  let p = dataStart
  for (const b of encoded) {
    out.set(b, p)
    p += b.byteLength
  }
  return out
}

function renameManifest(axml: Uint8Array, from: string, to: string): { out: Uint8Array; hits: number } {
  const view = new DataView(axml.buffer, axml.byteOffset, axml.byteLength)
  // 根 chunk header 8 字节，之后顺序排列子 chunk
  let p = 8
  const parts: Uint8Array[] = [axml.slice(0, 8)]
  let hits = 0
  while (p + 8 <= axml.byteLength) {
    const type = u16(view, p)
    const size = u32(view, p + 4)
    if (size < 8) break
    if (type === 0x0001) {
      const pool = readPool(axml, p)
      // 1) 与旧包名完全相同的串 = manifest 的 package 属性，必须改；
      // 2) com.mojang.minecraftpe.XXX 这类**类名**必须保留原样，否则 ActivityThread
      //    会按新包名去找类 → ClassNotFoundException 直接崩；
      // 3) 权限名（DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION）和 provider authorities
      //    （fileprovider / androidx-startup…）也要改，否则和已装的官方包
      //    冲突：INSTALL_FAILED_DUPLICATE_PERMISSION。
      //    判别方式：后缀「全大写」或「全小写」= 权限/authority；大小写混排 = 类名。
      pool.strings = pool.strings.map((s) => {
        if (s === from) {
          hits += 1
          return to
        }
        if (!s.startsWith(from + '.')) return s
        const suffix = s.slice(from.length + 1)
        const mixedCase = /[a-z]/.test(suffix) && /[A-Z]/.test(suffix)
        if (mixedCase) return s
        hits += 1
        return to + '.' + suffix
      })
      parts.push(buildPool(pool))
    } else {
      parts.push(axml.slice(p, p + size))
    }
    p += size
  }
  if (p < axml.byteLength) parts.push(axml.slice(p))

  const total = parts.reduce((n, b) => n + b.byteLength, 0)
  const out = new Uint8Array(total)
  let q = 0
  for (const b of parts) {
    out.set(b, q)
    q += b.byteLength
  }
  new DataView(out.buffer).setUint32(4, total, true)
  return { out, hits }
}

/* ---------------- resources.arsc 包名 ---------------- */

function renameArsc(arsc: Uint8Array, from: string, to: string): { out: Uint8Array; hits: number } {
  const out = arsc.slice()
  const view = new DataView(out.buffer, out.byteOffset, out.byteLength)
  let hits = 0

  const renameAt = (nameOff: number): boolean => {
    const max = 127
    const cur: number[] = []
    for (let i = 0; i < max; i += 1) {
      const ch = u16(view, nameOff + i * 2)
      if (ch === 0) break
      cur.push(ch)
    }
    if (String.fromCharCode(...cur) !== from) return false
    const target = to.length > max ? to.slice(0, max) : to
    for (let i = 0; i < max; i += 1) {
      view.setUint16(nameOff + i * 2, i < target.length ? target.charCodeAt(i) : 0, true)
    }
    hits += 1
    return true
  }

  // RES_TABLE_TYPE 的 size 覆盖整表，子 chunk（string pool / package）在它内部，
  // 所以必须进一层，不能像顶层那样一股脑 p += size 跳过。
  let p = 0
  while (p + 8 <= out.byteLength) {
    const type = u16(view, p)
    const size = u32(view, p + 4)
    if (size < 8) break
    if (type === 0x0002) {
      let q = p + 12
      const end = p + size
      while (q + 8 <= end) {
        const t2 = u16(view, q)
        const s2 = u32(view, q + 4)
        if (s2 < 8) break
        if (t2 === 0x0200) {
          // id(4) + name(128 wchar)
          renameAt(q + 12)
        }
        q += s2
      }
      break
    }
    p += size
  }
  return { out, hits }
}

/* ---------------- 主流程 ---------------- */

async function main() {
  const [input, output, newPkg] = process.argv.slice(2)
  if (!input || !output || !newPkg) {
    console.error('用法: repack-coexist.cjs <in.apk> <out.apk> <newPackage>')
    process.exit(1)
  }
  const file = new Blob([fs.readFileSync(input)])
  const index = await indexApk(file)
  const manifest = await readEntry(index, 'AndroidManifest.xml')
  const arsc = await readEntry(index, 'resources.arsc')

  const renamed = renameManifest(manifest, OLD, newPkg)
  console.log(`manifest: ${renamed.hits} 处包名替换`)
  if (!renamed.hits) throw new Error('manifest 里没找到包名，可能不是 AXML')

  const renamedArsc = renameArsc(arsc, OLD, newPkg)
  console.log(`arsc: ${renamedArsc.hits} 处 package name 替换`)

  // addition 一律按 Stored 写入：arsc 必须未压缩，manifest 也一起走这条路径
  const patched = patchApk(
    index,
    [
      { name: 'AndroidManifest.xml', data: renamed.out },
      { name: 'resources.arsc', data: renamedArsc.out },
    ],
    {
      // 原包的 v1 签名文件必须一起丢掉：signApkBlob 会在末尾再追加一套 META-INF，
      // 留着旧的会得到重名条目，安装器直接报 INSTALL_PARSE_FAILED_NOT_APK。
      shouldDrop: (n) =>
        n === 'AndroidManifest.xml' || n === 'resources.arsc' || n.startsWith('META-INF/'),
    },
  )

  console.log('重签…')
  const signed = await signApkBlob(patched, keyFromPem(DEFAULT_PRIVATE_KEY_PEM, DEFAULT_CERTIFICATE_PEM))
  fs.writeFileSync(output, Buffer.from(await signed.arrayBuffer()))
  console.log('ok →', output)
}

void main()
