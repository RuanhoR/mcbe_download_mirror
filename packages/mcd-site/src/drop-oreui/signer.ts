import forge from 'node-forge'
import { createSHA256 } from 'hash-wasm'
import { indexApk, patchApk, type ApkIndex } from './apkzip'

export interface GeneratedKey {
  privateKeyPem: string
  certificatePem: string
  privateKey: forge.pki.PrivateKey
  certificate: forge.pki.Certificate
  fingerprint: string
}

const V2_BLOCK_ID = 0x7109871a
const V3_BLOCK_ID = 0xf05368c0
const SIG_RSA_PKCS1_SHA256 = 0x0103
const ONE_MB = 1024 * 1024
const MAGIC = new TextEncoder().encode('APK Sig Block 42')

const u8 = (bytes: string): Uint8Array => {
  const out = new Uint8Array(bytes.length)
  for (let i = 0; i < bytes.length; i += 1) out[i] = bytes.charCodeAt(i) & 0xff
  return out
}

const binary = (bytes: Uint8Array): string => {
  let out = ''
  for (let i = 0; i < bytes.byteLength; i += 8192) out += String.fromCharCode(...bytes.subarray(i, i + 8192))
  return out
}

const concat = (parts: Uint8Array[]): Uint8Array => {
  const result = new Uint8Array(parts.reduce((sum, part) => sum + part.byteLength, 0))
  let offset = 0
  for (const part of parts) {
    result.set(part, offset)
    offset += part.byteLength
  }
  return result
}

const lp = (data: Uint8Array): Uint8Array => {
  const out = new Uint8Array(4 + data.byteLength)
  new DataView(out.buffer).setUint32(0, data.byteLength, true)
  out.set(data, 4)
  return out
}

const u32 = (value: number): Uint8Array => {
  const out = new Uint8Array(4)
  new DataView(out.buffer).setUint32(0, value, true)
  return out
}

const base64 = (bytes: Uint8Array): string => btoa(binary(bytes))

async function sha256(data: Uint8Array): Promise<Uint8Array> {
  return new Uint8Array(await crypto.subtle.digest('SHA-256', data as BufferSource))
}

function fingerprint(cert: forge.pki.Certificate): string {
  const md = forge.md.sha256.create()
  md.update(forge.asn1.toDer(forge.pki.certificateToAsn1(cert)).getBytes())
  return md.digest().toHex().toUpperCase().match(/.{2}/g)!.join(':')
}

/** 网页里不保存固定密钥：每次现场生成 RSA-2048 调试密钥 */
export function generateDebugKey(): GeneratedKey {
  const keys = forge.pki.rsa.generateKeyPair({ bits: 2048, e: 0x10001 })
  const certificate = forge.pki.createCertificate()
  certificate.publicKey = keys.publicKey
  certificate.serialNumber = Date.now().toString(16).padStart(16, '0')
  certificate.validity.notBefore = new Date(Date.now() - 60_000)
  certificate.validity.notAfter = new Date(Date.now() + 10 * 365 * 24 * 3600 * 1000)

  const subject = [
    { name: 'commonName', value: 'MCDownload Web Signer' },
    { name: 'organizationName', value: 'MCDownload' },
  ]
  certificate.setSubject(subject)
  certificate.setIssuer(subject)
  certificate.setExtensions([
    { name: 'basicConstraints', cA: false },
    { name: 'keyUsage', digitalSignature: true, keyEncipherment: true },
    { name: 'extKeyUsage', codeSigning: true },
  ])
  certificate.sign(keys.privateKey, forge.md.sha256.create())

  return {
    privateKeyPem: forge.pki.privateKeyToPem(keys.privateKey),
    certificatePem: forge.pki.certificateToPem(certificate),
    privateKey: keys.privateKey,
    certificate,
    fingerprint: fingerprint(certificate),
  }
}

export function keyFromPem(privateKeyPem: string, certificatePem: string): GeneratedKey {
  const privateKey = forge.pki.privateKeyFromPem(privateKeyPem)
  const certificate = forge.pki.certificateFromPem(certificatePem)
  return {
    privateKeyPem,
    certificatePem,
    privateKey,
    certificate,
    fingerprint: fingerprint(certificate),
  }
}

async function loadWebCryptoKey(key: GeneratedKey): Promise<CryptoKey> {
  const asn1 = forge.pki.wrapRsaPrivateKey(forge.pki.privateKeyToAsn1(key.privateKey))
  const der = u8(forge.asn1.toDer(asn1).getBytes())
  return crypto.subtle.importKey(
    'pkcs8',
    der as BufferSource,
    { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' },
    false,
    ['sign'],
  )
}

async function digestEntry(apk: Blob, index: ApkIndex, name: string): Promise<Uint8Array> {
  const entry = index.byName.get(name)!
  const local = new Uint8Array(await apk.slice(entry.localOffset, entry.localOffset + 30).arrayBuffer())
  const view = new DataView(local.buffer)
  const dataOffset = entry.localOffset + 30 + view.getUint16(26, true) + view.getUint16(28, true)
  const source = apk.slice(dataOffset, dataOffset + entry.compSize)

  // WASM SHA-256 增量摘要：比 forge 的纯 JS 实现快一个数量级
  const hasher = await createSHA256()
  let stream: ReadableStream<Uint8Array>
  if (entry.method === 8) {
    if (typeof DecompressionStream === 'undefined') {
      throw new Error('当前浏览器不支持流式解压，请用新版 Chrome / Edge')
    }
    stream = source.stream().pipeThrough(new DecompressionStream('deflate-raw')) as ReadableStream<Uint8Array>
  } else if (entry.method === 0) {
    stream = source.stream() as ReadableStream<Uint8Array>
  } else {
    throw new Error(`不支持的压缩方式 ${entry.method}`)
  }
  const reader = stream.getReader()
  try {
    for (;;) {
      const { done, value } = await reader.read()
      if (done) break
      hasher.update(value)
    }
  } catch (error) {
    throw new Error(
      `JAR v1 摘要失败（${name}，method=${entry.method}，compSize=${entry.compSize}）：${error instanceof Error ? error.message : error}`,
    )
  }
  return hasher.digest('binary')
}

interface SignatureParts {
  signedData: Uint8Array
  publicKey: Uint8Array
  certificate: Uint8Array
  minSdk: number
  maxSdk: number
}

async function buildScheme(parts: SignatureParts, cryptoKey: CryptoKey, version: 2 | 3): Promise<Uint8Array> {
  const signature = new Uint8Array(
    await crypto.subtle.sign('RSASSA-PKCS1-v1_5', cryptoKey, parts.signedData as BufferSource),
  )
  const signatureRecord = concat([u32(SIG_RSA_PKCS1_SHA256), lp(signature)])
  const signatures = lp(lp(signatureRecord))
  const signer =
    version === 2
      ? concat([lp(parts.signedData), signatures, lp(parts.publicKey)])
      : concat([
          lp(parts.signedData),
          u32(parts.minSdk),
          u32(parts.maxSdk),
          signatures,
          lp(parts.publicKey),
        ])
  return concat([u32(4 + signer.byteLength), lp(signer)])
}

async function contentDigest(apk: Blob, index: ApkIndex): Promise<Uint8Array> {
  const sectionEnds = [index.cdOffset, index.eocdOffset, apk.size]
  let sectionStart = 0
  const hashes: Uint8Array[] = []
  for (const end of sectionEnds) {
    for (let offset = sectionStart; offset < end; offset += ONE_MB) {
      const chunk = new Uint8Array(await apk.slice(offset, Math.min(offset + ONE_MB, end)).arrayBuffer())
      const prefixed = new Uint8Array(5 + chunk.byteLength)
      prefixed[0] = 0xa5
      new DataView(prefixed.buffer).setUint32(1, chunk.byteLength, true)
      prefixed.set(chunk, 5)
      hashes.push(await sha256(prefixed))
    }
    sectionStart = end
  }
  const top = new Uint8Array(5 + hashes.length * 32)
  top[0] = 0x5a
  new DataView(top.buffer).setUint32(1, hashes.length, true)
  let offset = 5
  for (const hash of hashes) {
    top.set(hash, offset)
    offset += 32
  }
  return sha256(top)
}

function signingBlock(pairs: Array<{ id: number; value: Uint8Array }>): Uint8Array {
  const buffers = pairs.map((pair) => {
    const pairSize = 4 + pair.value.byteLength
    const out = new Uint8Array(8 + pairSize)
    new DataView(out.buffer).setBigUint64(0, BigInt(pairSize), true)
    new DataView(out.buffer).setUint32(8, pair.id, true)
    out.set(pair.value, 12)
    return out
  })
  const pairsSize = buffers.reduce((sum, buffer) => sum + buffer.byteLength, 0)
  const blockSize = pairsSize + 8 + MAGIC.byteLength
  const out = new Uint8Array(8 + blockSize)
  const view = new DataView(out.buffer)
  view.setBigUint64(0, BigInt(blockSize), true)
  let offset = 8
  for (const buffer of buffers) {
    out.set(buffer, offset)
    offset += buffer.byteLength
  }
  view.setBigUint64(offset, BigInt(blockSize), true)
  out.set(MAGIC, offset + 8)
  return out
}

function asPart(bytes: Uint8Array): BlobPart {
  return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer
}

/** v1 逐条目流式解压 + v2/v3 按 1MB 分块摘要；整包不进内存。 */
export async function signApkBlob(
  unsigned: Blob,
  key: GeneratedKey,
  options: { onProgress?: (percent: number, label: string) => void } = {},
): Promise<Blob> {
  const report = options.onProgress ?? (() => undefined)
  const index = await indexApk(unsigned)

  let manifest = 'Manifest-Version: 1.0\r\n\r\n'
  let sfSections = ''
  let done = 0
  const entries = index.entries.filter((entry) => !entry.name.startsWith('META-INF/') && !entry.name.endsWith('/'))
  for (const entry of entries) {
    const digest = await digestEntry(unsigned, index, entry.name)
    const section = `Name: ${entry.name}\r\nSHA-256-Digest: ${base64(digest)}\r\n\r\n`
    manifest += section
    sfSections += `Name: ${entry.name}\r\nSHA-256-Digest: ${base64(await sha256(new TextEncoder().encode(section)))}\r\n\r\n`
    done += 1
    if (done % 20 === 0) report(90, `JAR v1 摘要 ${done}/${entries.length}`)
  }
  const manifestBytes = new TextEncoder().encode(manifest)
  const sfBytes = new TextEncoder().encode(
    'Signature-Version: 1.0\r\nCreated-By: 1.0 (Android)\r\n' +
      `SHA-256-Digest-Manifest: ${base64(await sha256(manifestBytes))}\r\n` +
      'X-Android-APK-Signed: 2, 3\r\n\r\n' +
      sfSections,
  )

  const p7 = forge.pkcs7.createSignedData()
  p7.content = forge.util.createBuffer(binary(sfBytes), 'raw')
  p7.addCertificate(key.certificate)
  p7.addSigner({
    key: key.privateKey as forge.pki.rsa.PrivateKey,
    certificate: key.certificate,
    digestAlgorithm: forge.pki.oids.sha256,
    authenticatedAttributes: [],
  })
  p7.sign()
  const rsa = u8(forge.asn1.toDer(p7.toAsn1()).getBytes())

  report(93, '写入 JAR 签名文件')
  const v1Blob = patchApk(
    index,
    [
      { name: 'META-INF/MANIFEST.MF', data: manifestBytes },
      { name: 'META-INF/CERT.SF', data: sfBytes },
      { name: 'META-INF/CERT.RSA', data: rsa },
    ],
    { append: true },
  )
  const v1Index = await indexApk(v1Blob)

  report(95, '计算 APK v2 分块摘要')
  const digest = await contentDigest(v1Blob, v1Index)
  const certificate = u8(forge.asn1.toDer(forge.pki.certificateToAsn1(key.certificate)).getBytes())
  const publicKey = u8(forge.asn1.toDer(forge.pki.publicKeyToAsn1(key.certificate.publicKey)).getBytes())
  const base: Omit<SignatureParts, 'signedData'> = {
    certificate,
    publicKey,
    minSdk: 24,
    maxSdk: 0x7fffffff,
  }
  const digestRecord = concat([u32(SIG_RSA_PKCS1_SHA256), lp(digest)])
  const digests = lp(lp(digestRecord))
  const certificates = lp(lp(certificate))
  const attributes = lp(new Uint8Array(0))
  const signedDataV2 = concat([digests, certificates, attributes])
  const signedDataV3 = concat([digests, certificates, u32(base.minSdk), u32(base.maxSdk), attributes])
  const cryptoKey = await loadWebCryptoKey(key)

  report(97, '生成 v2 / v3 签名')
  const v2 = await buildScheme({ ...base, signedData: signedDataV2 }, cryptoKey, 2)
  const v3 = await buildScheme({ ...base, signedData: signedDataV3 }, cryptoKey, 3)
  const block = signingBlock([
    { id: V2_BLOCK_ID, value: v2 },
    { id: V3_BLOCK_ID, value: v3 },
  ])

  const eocd = new Uint8Array(await v1Blob.slice(v1Index.eocdOffset, v1Blob.size).arrayBuffer())
  new DataView(eocd.buffer).setUint32(16, v1Index.cdOffset + block.byteLength, true)

  report(99, '输出已签名 APK')
  return new Blob(
    [
      v1Blob.slice(0, v1Index.cdOffset),
      asPart(block),
      v1Blob.slice(v1Index.cdOffset, v1Index.eocdOffset),
      asPart(eocd),
    ],
    { type: 'application/vnd.android.package-archive' },
  )
}
