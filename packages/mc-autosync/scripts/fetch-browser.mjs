#!/usr/bin/env node
/**
 * 预置 camoufox 浏览器二进制到 dist/native/（走 gh-proxy 镜像）。
 *
 * 用法：
 *   node scripts/fetch-browser.mjs            # 下载当前平台
 *   node scripts/fetch-browser.mjs --linux    # 下载 Linux x64（部署目标）
 *   node scripts/fetch-browser.mjs --win      # 下载 Windows x64
 *   node scripts/fetch-browser.mjs --all      # 两个都要
 *
 * 从 GitHub release 拿 pinned 版本（camoufox 包对应的 build），
 * 下载 zip 到 dist/native/camoufox-<platform>/ 并解压。
 * 运行时 findBinary() 会扫描 dist/native 找到可执行文件。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const NATIVE = path.join(ROOT, 'dist', 'native');
const GH_PROXY = process.env.GH_PROXY || 'https://gh-proxy.com';
const argv = process.argv.slice(2);
const PLATFORMS = argv.includes('--all')
  ? ['linux', 'win']
  : argv.includes('--linux') ? ['linux']
  : argv.includes('--win') ? ['win']
  : [process.platform === 'win32' ? 'win' : 'linux'];

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function fetchJson(url, ms = 30000) {
  const ctrl = new AbortController();
  const t = setTimeout(() => ctrl.abort(), ms);
  try {
    const res = await fetch(url, { headers: { 'User-Agent': 'mc-autosync', Accept: 'application/vnd.github+json' }, signal: ctrl.signal });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return await res.json();
  } finally { clearTimeout(t); }
}

/** 读 camoufox 包锁定版本（package 内的 pin） */
function pinnedVersion() {
  for (const f of ['node_modules/camoufox/dist/config.js', 'node_modules/camoufox/dist/version.js']) {
    const p = path.join(ROOT, f);
    if (!fs.existsSync(p)) continue;
    const text = fs.readFileSync(p, 'utf8');
    const m = /(\d{2,3})\.0-beta\.\d+/.exec(text);
    if (m) return m[0];
  }
  return '';
}

async function main() {
  fs.mkdirSync(NATIVE, { recursive: true });
  const pin = pinnedVersion();
  console.log('camoufox pinned version:', pin || '(latest)');

  // 拿 release 列表（API 直连，快）
  const releases = await fetchJson('https://api.github.com/repos/daijro/camoufox/releases?per_page=10');
  let rel = pin ? releases.find((r) => (r.tag_name || '').includes(pin)) : releases[0];
  if (!rel) rel = releases[0];
  console.log('使用 release:', rel.tag_name);

  for (const plat of PLATFORMS) {
    const suffix = plat === 'linux' ? 'lin.x86_64.zip' : 'win.x86_64.zip';
    const asset = (rel.assets || []).find((a) => a.name.endsWith(suffix));
    if (!asset) { console.error(`未找到 ${suffix} 资产`); continue; }
    const rawUrl = asset.browser_download_url;
    const url = `${GH_PROXY}/${rawUrl}`;
    const destDir = path.join(NATIVE, `camoufox-${plat}`);
    const zipPath = path.join(NATIVE, `camoufox-${plat}.zip`);
    fs.mkdirSync(destDir, { recursive: true });

    console.log(`[${plat}] 下载 ${(asset.size / 1048576).toFixed(0)}MB: ${url}`);
    // 带断点续传
    let offset = fs.existsSync(zipPath) ? fs.statSync(zipPath).size : 0;
    if (offset !== asset.size) {
      for (let attempt = 0; attempt < 5 && offset < asset.size; attempt++) {
        const headers = offset > 0 ? { Range: `bytes=${offset}-` } : {};
        const res = await fetch(url, { headers, signal: AbortSignal.timeout(180000) });
        if (!res.ok && res.status !== 206) throw new Error(`下载 HTTP ${res.status}`);
        const ws = fs.createWriteStream(zipPath, { flags: offset > 0 && res.status === 206 ? 'a' : 'w' });
        for await (const chunk of res.body) ws.write(chunk);
        await new Promise((resolve, reject) => { ws.end(resolve); ws.on('error', reject); });
        offset = fs.statSync(zipPath).size;
        if (offset < asset.size) { console.log(`  续传 ${offset}/${asset.size}`); await sleep(1000); }
      }
      if (offset < asset.size) throw new Error(`下载不完整 ${offset}/${asset.size}`);
    }

    // 解压（用系统 unzip 或 Node 自写 zip 解析）
    console.log(`[${plat}] 解压到 ${destDir}`);
    const { execFileSync } = await import('node:child_process');
    try {
      execFileSync('unzip', ['-o', '-q', zipPath, '-d', destDir], { stdio: 'inherit' });
    } catch (e) {
      // Windows 无 unzip：试 PowerShell Expand-Archive
      if (process.platform === 'win32') {
        execFileSync('powershell', ['-NoProfile', '-Command',
          `Expand-Archive -Path '${zipPath}' -DestinationPath '${destDir}' -Force`], { stdio: 'inherit' });
      } else throw e;
    }
    // 给可执行文件加执行位
    if (plat === 'linux') {
      const stack = [destDir];
      while (stack.length) {
        const dir = stack.pop();
        for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
          const full = path.join(dir, e.name);
          if (e.isDirectory()) stack.push(full);
          else if (/^camoufox$/i.test(e.name)) { fs.chmodSync(full, 0o755); console.log('  可执行:', full); }
        }
      }
    }
    fs.rmSync(zipPath, { force: true });
    console.log(`[${plat}] 完成`);
  }
  console.log('浏览器已预置到 dist/native/');
}

main().catch((e) => { console.error('失败：', e.stack || e.message); process.exit(1); });
