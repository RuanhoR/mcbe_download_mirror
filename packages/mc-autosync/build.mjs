#!/usr/bin/env node
/**
 * 构建：rolldown 把 src/main.mjs 打成单文件 dist/bundle.js。
 *
 * 关键：inline-config plugin（transform hook）把 config.json 的内容
 * （prepare.mjs 生成，含 token）替换进 config.mjs 的 __BUILTIN_CONFIG__ 占位——
 * bundle 拷到 Linux 即自带 token，运行时零配置。
 *
 * camoufox / playwright-core / node:* 保持 external（原生二进制走 dist/native）。
 * 其他依赖（含 139pan / share139 / r2 逻辑）全部打进单文件。
 */
import { rolldown } from 'rolldown';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = __dirname;
const CONFIG_PATH = path.join(ROOT, 'config.json');
const OUT = path.join(ROOT, 'dist');

/**
 * rolldown plugin：构建时把 config.json 内联进 config.mjs 的 builtin() 占位。
 * 源码直跑时占位求值为 {}（__BUILTIN_CONFIG__ 未定义），构建后被替换成真实配置对象。
 */
function inlineConfigPlugin(configObj) {
  const PLACEHOLDER = 'typeof __BUILTIN_CONFIG__ !== \'undefined\' ? __BUILTIN_CONFIG__ : {}';
  const replacement = `(${JSON.stringify(configObj)})`;
  return {
    name: 'mc-autosync-inline-config',
    transform(code, id) {
      const normalized = String(id).replace(/\\/g, '/');
      if (!normalized.endsWith('/src/config.mjs')) return null;
      if (!code.includes('__BUILTIN_CONFIG__')) return null;
      const out = code.replace(PLACEHOLDER, replacement);
      if (out === code) {
        throw new Error('inline-config: 未找到 __BUILTIN_CONFIG__ 占位，检查 config.mjs 的 builtin()');
      }
      return { code: out, map: null };
    },
  };
}

let configObj = {};
if (fs.existsSync(CONFIG_PATH)) {
  try { configObj = JSON.parse(fs.readFileSync(CONFIG_PATH, 'utf8')); } catch (e) { console.warn('config.json 解析失败:', e.message); }
}

fs.mkdirSync(path.join(OUT, 'native'), { recursive: true });

const bundle = await rolldown({
  input: path.join(ROOT, 'src', 'main.mjs'),
  // camoufox/playwright-core 含原生 .node 模块，不能打进 JS bundle：
  // 作为 external，运行时从 dist/native/node_modules 加载（随 dist 一起发布）。
  external: ['camoufox', 'playwright-core', /^node:/],
  platform: 'node',
  plugins: [inlineConfigPlugin(configObj)],
});

await bundle.write({
  file: path.join(OUT, 'bundle.js'),
  format: 'esm',
  sourcemap: true,
  codeSplitting: false, // 强制单文件（动态 import 内联）
});
await bundle.close();

// config.json 拷进 dist（运行时兜底/审计用）
if (fs.existsSync(CONFIG_PATH)) fs.copyFileSync(CONFIG_PATH, path.join(OUT, 'config.json'));

const redact = (s) => (s ? `${String(s).slice(0, 6)}…(${String(s).length})` : '<空>');
console.log('构建完成：dist/bundle.js');
console.log('  内联 yidongAuth  ', redact(configObj.yidongAuth));
console.log('  内联 r2AccessKey ', redact(configObj.r2AccessKey));
console.log('  内联 r2SecretKey ', redact(configObj.r2SecretKey));
console.log('  内联 r2Endpoint  ', configObj.r2Endpoint);
console.log('  内联 r2Region    ', configObj.r2Region, '/ bucket', configObj.r2Bucket);
console.log('  内联 userDomainId', redact(configObj.userDomainId));
