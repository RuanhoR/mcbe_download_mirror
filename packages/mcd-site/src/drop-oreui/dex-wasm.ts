/** Go/WASM 版 dexlib2 替代：改写 MainActivity.onCreate，插入 SoLoader.loadLibrary(Context)。 */

interface GoRuntime {
  importObject: WebAssembly.Imports
  run: (instance: WebAssembly.Instance) => Promise<void>
}

interface GoGlobal {
  Go?: new () => GoRuntime
  dexPatch?: (bytes: Uint8Array) => Uint8Array | { error: string }
}

let ready: Promise<(bytes: Uint8Array) => Uint8Array> | undefined

function loadScript(src: string): Promise<void> {
  return new Promise((resolve, reject) => {
    if (document.querySelector(`script[src="${src}"]`)) return resolve()
    const script = document.createElement('script')
    script.src = src
    script.onload = () => resolve()
    script.onerror = () => reject(new Error(`加载 ${src} 失败`))
    document.head.appendChild(script)
  })
}

async function init(): Promise<(bytes: Uint8Array) => Uint8Array> {
  await loadScript('/wasm_exec.js')
  const g = globalThis as unknown as GoGlobal
  if (!g.Go) throw new Error('Go WASM 运行时未就绪')
  const go = new g.Go()
  const wasm = await fetch('/dexpatch.wasm')
  if (!wasm.ok) throw new Error(`加载 dexpatch.wasm 失败：HTTP ${wasm.status}`)
  const result = await WebAssembly.instantiate(await wasm.arrayBuffer(), go.importObject)
  void go.run(result.instance)
  if (!g.dexPatch) throw new Error('dexPatch 未导出')
  return (bytes: Uint8Array) => {
    const out = g.dexPatch!(bytes)
    if (out instanceof Uint8Array) return out
    if (out && typeof out.error === 'string') throw new Error(out.error)
    throw new Error('dexPatch 返回了未知类型')
  }
}

export function patchDex(bytes: Uint8Array): Promise<Uint8Array> {
  ready ??= init()
  return ready.then((fn) => fn(bytes))
}
