#!/usr/bin/env node
/**
 * 把 camoufox + playwright-core（含原生 .node 依赖）装到 dist/native/node_modules，
 * 随 dist 一起发布到 Linux。用 pnpm 在隔离目录安装（--ignore-workspace），
 * 不污染 workspace，也不用 npm。
 */
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const NATIVE = path.join(ROOT, 'dist', 'native');

fs.mkdirSync(NATIVE, { recursive: true });

// 读本包锁定的版本，保持一致
const pkg = JSON.parse(fs.readFileSync(path.join(ROOT, 'package.json'), 'utf8'));
const deps = {
  camoufox: pkg.dependencies.camoufox,
  'playwright-core': pkg.dependencies['playwright-core'],
};

fs.writeFileSync(path.join(NATIVE, 'package.json'), JSON.stringify({
  name: 'mc-autosync-native-deps',
  private: true,
  type: 'module',
  dependencies: deps,
}, null, 2), 'utf8');

console.log('安装原生依赖到 dist/native/node_modules：', deps);
execFileSync('pnpm', ['install', '--ignore-workspace', '--no-frozen-lockfile'], {
  cwd: NATIVE,
  stdio: 'inherit',
  shell: process.platform === 'win32', // Windows 上 pnpm 是 .cmd，需 shell
  env: { ...process.env },
});
console.log('原生依赖已就绪：dist/native/node_modules');
