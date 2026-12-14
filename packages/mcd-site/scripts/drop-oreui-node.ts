import { readFile, writeFile, mkdtemp, rm } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { indexApk, patchApk, readEntry, type ZipAddition } from '../src/drop-oreui/apkzip';
import { injectedMarker } from '../src/drop-oreui/config';
import {
  DEFAULT_CERTIFICATE_PEM,
  DEFAULT_PRIVATE_KEY_PEM,
} from '../src/drop-oreui/default-key';
import { keyFromPem, signApkBlob } from '../src/drop-oreui/signer';

const PATCHED_DEX_MARKER = 'Lcom/mojang/minecraftpe/SoLoader;';

/** 把 APK 里某个 entry 解出来落盘（给构建期特征码推导用，只取 libminecraftpe.so）。 */
export async function extractApkEntry(
  inputFile: string,
  entryName: string,
  outputFile: string,
): Promise<number> {
  const input = await readFile(inputFile);
  const ab = input.buffer.slice(input.byteOffset, input.byteOffset + input.byteLength);
  const index = await indexApk(new Blob([ab as ArrayBuffer]));
  if (!index.byName.has(entryName)) throw new Error(`APK 里没有 ${entryName}`);
  const data = await readEntry(index, entryName);
  await writeFile(outputFile, data);
  return data.byteLength;
}


/** 供 cf-worker-api 脚本用 esbuild 打包后在 Node 里调用：本地生成去 OreUI APK。 */
export async function preprocessApkFile(
  inputFile: string,
  outputFile: string,
  vendorDir: string,
  dexDir: string,
): Promise<{ size: number; sha256: string }> {
  let input = await readFile(inputFile);
  const ab = input.buffer.slice(input.byteOffset, input.byteOffset + input.byteLength);
  input = Buffer.alloc(0);
  const blob = new Blob([ab as ArrayBuffer]);
  const index = await indexApk(blob);
  if (!index.byName.has('lib/arm64-v8a/libminecraftpe.so')) {
    throw new Error('APK 里没有 arm64-v8a/libminecraftpe.so');
  }

  const work = await mkdtemp(path.join(tmpdir(), 'drop-oreui-'));
  const replaced = new Set<string>();
  const additions: ZipAddition[] = [];

  try {
    // 关键：一键包会改写原 dex 里 MainActivity.onCreate，插入 SoLoader.loadLibrary(Context)。
    // 只多塞一个 dex 不够，原类没被调用。
    for (const entry of index.entries) {
      if (!/^classes\d*\.dex$/.test(entry.name)) continue;
      const bytes = await readEntry(index, entry.name);
      const text = new TextDecoder().decode(bytes);
      if (text.includes(PATCHED_DEX_MARKER)) {
        replaced.add(entry.name); // 已经改过，下面会用新 dex 覆盖
        continue;
      }
      if (!text.includes('Lcom/mojang/minecraftpe/MainActivity;') || !text.includes('onCreate')) continue;

      const inFile = path.join(work, entry.name);
      const outFile = path.join(work, `patched-${entry.name}`);
      await writeFile(inFile, bytes);
      // dexlib2 改写：Go/WASM 版会产生 dexdump 不认的 map_list，不可用于产出
      const cp = ['.', 'dexlib2-2.5.2.jar', 'guava-26.0-android.jar'].join(path.delimiter);
      const result = spawnSync('java', ['-cp', cp, 'DexPatch', inFile, outFile], {
        cwd: dexDir, encoding: 'utf8', maxBuffer: 4 * 1024 * 1024,
      });
      if (result.status === 2) continue;
      if (result.status !== 0) {
        const message = `${result.stderr || result.stdout || ''}`;
        if (message.includes('onCreate not found')) continue;
        throw new Error(`dex 改写失败（${entry.name}）：${message.slice(0, 300)}`);
      }
      additions.push({ name: entry.name, data: new Uint8Array(await readFile(outFile)) });
      replaced.add(entry.name);
    }

    let dexName = 'classes.dex';
    let dexIndex = 1;
    while (index.byName.has(dexName) || additions.some((a) => a.name === dexName)) {
      dexIndex += 1;
      dexName = `classes${dexIndex}.dex`;
    }

    additions.unshift(
      {
        name: 'lib/arm64-v8a/libForceCloseOreUI.so',
        data: new Uint8Array(await readFile(path.join(vendorDir, 'libForceCloseOreUI_standalone.so'))),
      },
      { name: dexName, data: new Uint8Array(await readFile(path.join(vendorDir, 'inject_classes.dex'))) },
      { name: 'yinghuaji', data: new Uint8Array(await readFile(path.join(vendorDir, 'yinghuaji'))) },
    );

    const patched = patchApk(index, additions, {
      shouldDrop: (name) =>
        name.startsWith('META-INF/') ||
        name === 'lib/arm64-v8a/libForceCloseOreUI.so' ||
        name === 'lib/arm64-v8a/libpreloader.so' ||
        name === 'yinghuaji' ||
        replaced.has(name),
    });

    const signed = await signApkBlob(patched, keyFromPem(DEFAULT_PRIVATE_KEY_PEM, DEFAULT_CERTIFICATE_PEM));
    const out = Buffer.from(await signed.arrayBuffer());
    await writeFile(outputFile, out);
    return { size: out.byteLength, sha256: createHash('sha256').update(out).digest('hex') };
  } finally {
    await rm(work, { recursive: true, force: true });
  }
}
