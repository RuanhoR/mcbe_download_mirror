#!/usr/bin/env node
/** 构建并启动客户端（GUI 进程独立运行，控制台立即返回）。 */
'use strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn, spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN = path.join(__dirname, '..');
const EXE = path.join(WIN, 'bin', 'MCDownload.Client.exe');
const SKIP_BUILD = process.argv.includes('--no-build');

if (!SKIP_BUILD) {
  const r = spawnSync(process.execPath, [path.join(__dirname, 'build.mjs')], { stdio: 'inherit', cwd: WIN });
  if (r.status !== 0) process.exit(r.status || 1);
}
if (!fs.existsSync(EXE)) {
  console.error('找不到 ' + EXE);
  process.exit(1);
}
const child = spawn(EXE, [], { cwd: path.dirname(EXE), detached: true, stdio: 'ignore', windowsHide: false });
child.unref();
console.log('已启动 ' + EXE);
