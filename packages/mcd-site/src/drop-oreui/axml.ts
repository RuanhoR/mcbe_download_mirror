/** 移植自上游 src/mc_version.h：只读 versionName / package，不引第三方 AXML 库 */
export interface ManifestInfo {
  versionName?: string
  packageName?: string
}

const u16 = (view: DataView, offset: number) => view.getUint16(offset, true)
const u32 = (view: DataView, offset: number) => view.getUint32(offset, true)

export function parseAxml(data: Uint8Array): ManifestInfo {
  if (data.byteLength < 8) return {}
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength)
  if (u16(view, 0) !== 0x0003) return {}

  let poolOffset = 0
  let poolUtf8 = false
  let havePool = false
  let p = u16(view, 2)
  const result: ManifestInfo = {}

  const poolString = (index: number): string => {
    if (!havePool || poolOffset + 28 > data.byteLength) return ''
    const count = u32(view, poolOffset + 8)
    if (index >= count) return ''
    const base = poolOffset + u32(view, poolOffset + 20)
    const offPos = poolOffset + 28 + index * 4
    if (offPos + 4 > data.byteLength) return ''
    let cursor = base + u32(view, offPos)
    if (cursor >= data.byteLength) return ''
    if (poolUtf8) {
      let charCount = data[cursor++]!
      if (charCount & 0x80) {
        if (cursor >= data.byteLength) return ''
        charCount = ((charCount & 0x7f) << 8) | data[cursor++]!
      }
      let byteLength = data[cursor++]!
      if (byteLength & 0x80) {
        if (cursor >= data.byteLength) return ''
        byteLength = ((byteLength & 0x7f) << 8) | data[cursor++]!
      }
      if (cursor + byteLength > data.byteLength) return ''
      return new TextDecoder().decode(data.subarray(cursor, cursor + byteLength))
    }
    if (cursor + 2 > data.byteLength) return ''
    const length = u16(view, cursor)
    cursor += 2
    if (cursor + length * 2 > data.byteLength) return ''
    let text = ''
    for (let i = 0; i < length; i += 1) {
      const code = u16(view, cursor + i * 2)
      text += code < 0x80 ? String.fromCharCode(code) : '?'
    }
    return text
  }

  while (p + 8 <= data.byteLength) {
    const chunkView = new DataView(data.buffer, data.byteOffset + p, 8)
    const type = u16(chunkView, 0)
    const size = u32(chunkView, 4)
    if (size < 8 || p + size > data.byteLength) break
    if (type === 0x0001 && size >= 28) {
      poolOffset = p
      poolUtf8 = (u32(new DataView(data.buffer, data.byteOffset + p + 16), 0) & 0x100) !== 0
      havePool = true
    } else if (type === 0x0102 && havePool && size >= 36) {
      const element = poolString(u32(new DataView(data.buffer, data.byteOffset + p + 20), 0))
      if (element === 'manifest') {
        const attrBase = p + 16
        const attrStart = u16(new DataView(data.buffer, data.byteOffset + p + 24), 0)
        const attrSize = u16(new DataView(data.buffer, data.byteOffset + p + 26), 0)
        const attrCount = u16(new DataView(data.buffer, data.byteOffset + p + 28), 0)
        if (attrSize < 20) break
        for (let i = 0; i < attrCount; i += 1) {
          const ap = attrBase + attrStart + i * attrSize
          if (ap + 20 > p + size || ap + 20 > data.byteLength) break
          const attr = new DataView(data.buffer, data.byteOffset + ap, 20)
          const name = poolString(u32(attr, 4))
          if (name !== 'versionName' && name !== 'package') continue
          const raw = u32(attr, 8)
          const value = poolString(raw !== 0xffffffff ? raw : u32(attr, 16))
          if (name === 'versionName') result.versionName = value
          else result.packageName = value
        }
        break
      }
    }
    p += size
  }
  return result
}
