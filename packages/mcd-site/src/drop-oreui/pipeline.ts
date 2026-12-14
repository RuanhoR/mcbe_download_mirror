import { fetchAsset } from './assets'
import type { SpillBuffer } from './blob-store'
import { indexApk, patchApk, readEntry, type ApkIndex, type ZipAddition } from './apkzip'
import { injectedMarker } from './config'
import { patchDex } from './dex-wasm'
import { fetchBlobToSpill, formatBytes } from './download'
import { parseAxml } from './axml'
import { keyFromPem, signApkBlob, type GeneratedKey } from './signer'
import { DEFAULT_CERTIFICATE_PEM, DEFAULT_PRIVATE_KEY_PEM } from './default-key'

export type SoVariant = 'dependency' | 'standalone'

export interface BuildCallbacks {
  onLog: (message: string) => void
  onStage: (stage: string) => void
  onProgress: (percent: number, label: string) => void
}

export interface BuildResult {
  blob: Blob
  filename: string
  size: number
}

const INJECT_PATH = 'lib/arm64-v8a/libForceCloseOreUI.so'
const PRELOADER_PATH = 'lib/arm64-v8a/libpreloader.so'

let spillBuffers: SpillBuffer[] = []
let unifiedKey: GeneratedKey | undefined

/** 默认统一自签名：同一把钥匙，重打包可以覆盖安装，不必卸载丢存档 */
function defaultSigningKey(): GeneratedKey {
  return (unifiedKey ??= keyFromPem(DEFAULT_PRIVATE_KEY_PEM, DEFAULT_CERTIFICATE_PEM))
}

export async function discardBuffers(): Promise<void> {
  const buffers = spillBuffers
  spillBuffers = []
  await Promise.all(buffers.map((buffer) => buffer.discard().catch(() => undefined)))
}

async function isStaleDex(index: ApkIndex, name: string): Promise<boolean> {
  if (!/^classes\d*\.dex$/.test(name)) return false
  try {
    const bytes = await readEntry(index, name)
    const text = new TextDecoder().decode(bytes)
    return text.includes(injectedMarker) || text.includes('Lcom/mojang/minecraftpe/SoLoader;')
  } catch {
    return false
  }
}

/**
 * 输入一个已解析好的 APK 直链，输出注入并重新签名的 APK Blob。
 * 密钥不传就现场生成一次性调试密钥。
 */
export async function buildNoOreUiApk(
  options: {
    apkUrl: string
    version: string
    arch: 'v8a' | 'v7a'
    variant?: SoVariant
    signingKey?: GeneratedKey
  },
  callbacks: BuildCallbacks,
  signal?: AbortSignal,
): Promise<BuildResult> {
  const { onLog, onStage, onProgress } = callbacks
  await discardBuffers()
  const key = options.signingKey ?? defaultSigningKey()

  onStage('download')
  onLog('开始下载原版 APK')
  const { blob: apk, buffer } = await fetchBlobToSpill(options.apkUrl, {
    signal,
    onProgress: ({ loaded, total }) => {
      const percent = total ? Math.min(70, Math.round((loaded / total) * 70)) : 0
      onProgress(percent, `下载 APK ${formatBytes(loaded)}${total ? ` / ${formatBytes(total)}` : ''}`)
    },
  })
  spillBuffers = [buffer]
  onLog(`原版 APK：${formatBytes(apk.size)}（4MB 切片缓存在 IndexedDB）`)

  onStage('inspect')
  onProgress(72, '检查 APK 结构')
  const index = await indexApk(apk)
  if (!index.byName.has('lib/arm64-v8a/libminecraftpe.so')) {
    throw new Error('APK 里没有 arm64-v8a/libminecraftpe.so；本方案只支持 arm64-v8a 包')
  }
  const manifest = parseAxml(await readEntry(index, 'AndroidManifest.xml'))
  onLog(`清单：versionName=${manifest.versionName ?? '未知'}，package=${manifest.packageName ?? '未知'}`)

  onStage('assets')
  const additions: ZipAddition[] = []
  const names =
    (options.variant ?? 'standalone') === 'dependency'
      ? (['libForceCloseOreUI.so', 'libpreloader.so'] as const)
      : (['libForceCloseOreUI_standalone.so'] as const)
  for (const name of names) {
    const path = name === 'libpreloader.so' ? PRELOADER_PATH : INJECT_PATH
    const { bytes, report } = await fetchAsset(name, {
      signal,
      onMessage: onLog,
      onProgress: (loaded, total) =>
        onProgress(76, `获取 ${name} ${formatBytes(loaded)}${total ? ` / ${formatBytes(total)}` : ''}`),
    })
    if (report.sizeWarning) onLog(`警告：${name} 大小与预期不符，请确认上游是否更新`)
    additions.push({ name: path, data: bytes })
  }

  const staleDex = new Set<string>()
  const replacedDex = new Set<string>()
  onStage('dex')
  onProgress(77, 'WASM 改写 MainActivity.onCreate')
  for (const name of index.entries.map((entry) => entry.name)) {
    if (await isStaleDex(index, name)) {
      staleDex.add(name)
      continue
    }
    const bytes = await readEntry(index, name)
    const text = new TextDecoder().decode(bytes)
    if (!text.includes('Lcom/mojang/minecraftpe/MainActivity;') || !text.includes('onCreate')) continue
    try {
      const patchedDex = await patchDex(bytes)
      additions.push({ name, data: patchedDex })
      replacedDex.add(name)
      onLog(`已改写 ${name}：插入 SoLoader.loadLibrary`)
    } catch (e) {
      onLog(`WARN ${name} 改写失败，跳过：${e instanceof Error ? e.message : e}`)
    }
  }
  let dexIndex = 1
  let dexName = 'classes.dex'
  while (
    index.byName.has(dexName) ||
    replacedDex.has(dexName) ||
    additions.some((a) => a.name === dexName)
  ) {
    dexIndex += 1
    dexName = `classes${dexIndex}.dex`
  }
  for (const name of ['inject_classes.dex', 'yinghuaji'] as const) {
    const { bytes } = await fetchAsset(name, {
      signal,
      onMessage: onLog,
      onProgress: (loaded, total) =>
        onProgress(82, `获取 ${name} ${formatBytes(loaded)}${total ? ` / ${formatBytes(total)}` : ''}`),
    })
    additions.push({ name: name === 'inject_classes.dex' ? dexName : name, data: bytes })
  }

  onStage('patch')
  onProgress(84, '写入注入文件')
  const patched = patchApk(index, additions, {
    shouldDrop: (name) =>
      name.startsWith('META-INF/') ||
      name === INJECT_PATH ||
      name === PRELOADER_PATH ||
      name === 'yinghuaji' ||
      staleDex.has(name) || replacedDex.has(name),
  })

  onStage('sign')
  onProgress(88, '重新签名（v1 + v2 + v3）')
  const signed = await signApkBlob(patched, key, {
    onProgress: (percent, label) => onProgress(percent, label),
  })

  onProgress(100, '完成')
  onLog('签名完成：v1 / v2 / v3')
  return {
    blob: signed,
    filename: `MinecraftPE_${options.version}_${options.arch}_no-oreui.apk`,
    size: signed.size,
  }
}
