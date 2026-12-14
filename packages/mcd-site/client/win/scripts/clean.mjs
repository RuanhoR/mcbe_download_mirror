#!/usr/bin/env node
/** 清理构建产物与本地缓存（只删 client/win 自己的目录，不碰用户数据）。 */
'use strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN = path.join(__dirname, '..');
const targets = ['bin', 'obj', '.cache'];
for (const t of targets) {
  const p = path.join(WIN, t);
  if (fs.existsSync(p)) {
    fs.rmSync(p, { recursive: true, force: true });
    console.log('已删除 ' + path.relative(WIN, p));
  }
}
console.log('注意：resources/help.json / attachments.json / localhost.cer 与 %LOCALAPPDATA%\\MCDownload 下的用户数据未动');
