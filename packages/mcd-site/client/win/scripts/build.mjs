#!/usr/bin/env node
/**
 * 编译 client/win 的 VB.NET 客户端。
 *
 * 不依赖 .NET SDK / Visual Studio / NuGet：直接用 Windows 自带的
 * %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\vbc.exe 把 src 下全部 .vb 编成
 * 一个 WinForms exe（.NET Framework 4.8，Win10/11 开箱可跑）。
 *
 *   node scripts/build.mjs              生成附件清单/回调证书 → 编译 → 复制资源
 *   node scripts/build.mjs --no-cert   不重新生成证书
 *   node scripts/build.mjs --verbose   打印完整 vbc 命令行
 *
 * 资源用 /resource 内嵌进 exe（help.json / attachments.json / localhost.pfx），
 * 同时复制一份到 bin/resources/ 便于不重新编译就更新知识库。
 */
'use strict';

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN = path.join(__dirname, '..');
const SRC = path.join(WIN, 'src');
const RES = path.join(WIN, 'resources');
const BIN = path.join(WIN, 'bin');
const OUT_EXE = path.join(BIN, 'MCDownload.Client.exe');
const argv = process.argv.slice(2);
const VERBOSE = argv.includes('--verbose');

function findVbc() {
  const candidates = [
    process.env.VBC_PATH || '',
    path.join(process.env.WINDIR || 'C:/Windows', 'Microsoft.NET/Framework64/v4.0.30319/vbc.exe'),
    path.join(process.env.WINDIR || 'C:/Windows', 'Microsoft.NET/Framework/v4.0.30319/vbc.exe'),
  ].filter(Boolean);
  for (const c of candidates) if (fs.existsSync(c)) return c;
  throw new Error('找不到 vbc.exe（.NET Framework 4.x）。可用 VBC_PATH 指定');
}

function walk(dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) out.push(...walk(full));
    else if (entry.name.toLowerCase().endsWith('.vb')) out.push(full);
  }
  return out;
}

function run(label, command, args, opts = {}) {
  const r = spawnSync(command, args, { encoding: 'utf8', windowsHide: true, ...opts });
  if (r.error) throw new Error(`${label} 无法启动：${r.error.message}`);
  if (r.status !== 0) {
    console.error((r.stdout || '') + (r.stderr || ''));
    throw new Error(`${label} 失败（exit ${r.status}）`);
  }
  return (r.stdout || '').trim();
}

function ensureResources() {
  fs.mkdirSync(RES, { recursive: true });
  // 附件清单是本地解析（读 mcd-site 源码），每次构建都刷新，防止站点改了 dindex 客户端还用旧的
  run('生成附件清单', process.execPath, [path.join(__dirname, 'sync-attachments.mjs')], { cwd: WIN });
  if (!argv.includes('--no-icon')) {
    run('生成站点图标', process.execPath, [path.join(__dirname, 'make-icon.mjs')], { cwd: WIN });
  }
  for (const f of ['help.json', 'attachments.json', 'app.ico']) {
    if (!fs.existsSync(path.join(RES, f))) {
      throw new Error(`缺少 resources/${f}；先跑对应的 sync-*/make-* 脚本`);
    }
  }
  if (!argv.includes('--no-cert')) {
    run('生成/校验本地回调证书', process.execPath, [path.join(__dirname, 'make-cert.mjs')], { cwd: WIN });
  }
  if (!fs.existsSync(path.join(RES, 'localhost.pfx'))) {
    throw new Error('缺少 resources/localhost.pfx（本地 OAuth 回调需要 HTTPS 证书）');
  }
}

function main() {
  ensureResources();
  const vbc = findVbc();
  const fw = path.dirname(vbc);
  const refs = [
    'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
    'System.Net.Http.dll', 'System.Web.Extensions.dll', 'System.Management.dll',
    'System.Runtime.Serialization.dll', 'System.Xml.dll', 'System.Data.dll',
    'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Security.dll',
  ];
  for (const r of refs) if (!fs.existsSync(path.join(fw, r))) throw new Error(`缺少引用程序集 ${r}`);

  const sources = walk(SRC);
  if (!sources.length) throw new Error('src/ 下没有 .vb 源文件');

  fs.mkdirSync(BIN, { recursive: true });
  const args = [
    '/nologo', '/target:winexe', '/platform:anycpu',
    '/out:' + OUT_EXE,
    '/rootnamespace:MCDownload',
    '/optionexplicit+', '/optioninfer+', '/optionstrict-',
    '/optimize+', '/debug-', '/utf8output', '/codepage:65001', '/nowarn:42358',
    '/win32manifest:' + path.join(SRC, 'app.manifest'),
    '/win32icon:' + path.join(RES, 'app.ico'),
    ...refs.map((r) => '/reference:' + path.join(fw, r)),
    '/resource:' + path.join(RES, 'help.json') + ',MCDownload.help.json',
    '/resource:' + path.join(RES, 'attachments.json') + ',MCDownload.attachments.json',
    '/resource:' + path.join(RES, 'localhost.pfx') + ',MCDownload.localhost.pfx',
    '/resource:' + path.join(RES, 'app.ico') + ',MCDownload.app.ico',
    ...sources,
  ];
  if (VERBOSE) console.log(vbc, args.join(' '));
  console.log(`编译 ${sources.length} 个 VB 源文件 → ${path.relative(WIN, OUT_EXE)}`);
  let compiled;
  try {
    compiled = run('vbc', vbc, args, { cwd: WIN });
  } catch (err) {
    console.error('\n编译失败。常见原因：VB 语法/类型错误（详见上方 vbc 输出）。');
    throw err;
  }
  if (compiled) console.log(compiled);

  fs.mkdirSync(path.join(BIN, 'resources'), { recursive: true });
  for (const f of ['help.json', 'attachments.json', 'help.txt', 'localhost.cer', 'app.ico']) {
    const from = path.join(RES, f);
    if (fs.existsSync(from)) fs.copyFileSync(from, path.join(BIN, 'resources', f));
  }
  const size = fs.statSync(OUT_EXE).size;
  console.log(`完成：${OUT_EXE}（${(size / 1024).toFixed(0)} KB）`);
  console.log('运行：node scripts/run.mjs 或双击 bin/MCDownload.Client.exe');
}

try {
  main();
} catch (err) {
  console.error(err.message || err);
  process.exitCode = 1;
}
