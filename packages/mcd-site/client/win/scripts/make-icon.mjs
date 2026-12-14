#!/usr/bin/env node
/**
 * 用 mcd-site/public/favicon.svg（站点那个草方块）生成客户端图标 resources/app.ico。
 *
 * 和 sync-help.mjs 一样走真实 Edge + CDP：把 SVG 内联进一个 100% 尺寸的透明页面，
 * 用 Emulation.setDeviceMetricsOverride 逐档改视口，Page.captureScreenshot
 * (omitBackground) 拿透明 PNG，最后自己拼 ICO（Vista+ 支持 PNG 压缩帧）。
 * 这样多尺寸都是矢量重采样，而不是把一张大图硬缩。
 *
 *   node scripts/make-icon.mjs [--force]
 */
'use strict';

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn, spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN = path.join(__dirname, '..');
const SITE = path.join(WIN, '..', '..');
const SVG = path.join(SITE, 'public', 'favicon.svg');
const OUT = path.join(WIN, 'resources', 'app.ico');
const CACHE = path.join(WIN, '.cache', 'edge-icon');
const PORT = 9349;
const SIZES = [16, 24, 32, 48, 64, 128, 256];
const FORCE = process.argv.includes('--force');

if (!FORCE && fs.existsSync(OUT)) {
  console.log('图标已存在，跳过（--force 重新生成）');
  process.exit(0);
}
if (!fs.existsSync(SVG)) throw new Error('找不到 ' + SVG);

function edgePath() {
  const list = [
    process.env.EDGE_PATH || '',
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
    path.join(process.env.LOCALAPPDATA || '', 'Microsoft/Edge/Application/msedge.exe'),
  ].filter(Boolean);
  for (const p of list) if (fs.existsSync(p)) return p;
  throw new Error('找不到 msedge.exe，无法把 SVG 渲染成图标帧');
}

class CDP {
  constructor(url) { this.url = url; this.id = 1; this.pending = new Map(); }
  async open() {
    this.ws = new WebSocket(this.url);
    await new Promise((resolve, reject) => {
      const fail = () => reject(new Error('CDP WebSocket 连接失败'));
      this.ws.addEventListener('open', () => { this.ws.removeEventListener('error', fail); resolve(); }, { once: true });
      this.ws.addEventListener('error', fail, { once: true });
    });
    this.ws.addEventListener('message', (ev) => {
      let m; try { m = JSON.parse(String(ev.data)); } catch { return; }
      if (m.id == null) return;
      const p = this.pending.get(m.id);
      if (!p) return;
      this.pending.delete(m.id);
      if (m.error) p.reject(new Error(m.error.message)); else p.resolve(m.result || {});
    });
  }
  send(method, params = {}, sessionId) {
    const id = this.id++;
    const payload = { id, method, params };
    if (sessionId) payload.sessionId = sessionId;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify(payload));
      setTimeout(() => { if (this.pending.has(id)) { this.pending.delete(id); reject(new Error('CDP 超时: ' + method)); } }, 20000);
    });
  }
  close() { try { this.ws.close(); } catch { /* ignore */ } }
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** ICONDIR + N 个 ICONDIRENTRY + 各帧 PNG 数据。size=256 时宽高字节写 0。 */
function buildIco(frames) {
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(frames.length, 4);
  const dir = Buffer.alloc(16 * frames.length);
  let offset = 6 + dir.length;
  frames.forEach((f, i) => {
    const at = i * 16;
    dir.writeUInt8(f.size >= 256 ? 0 : f.size, at);
    dir.writeUInt8(f.size >= 256 ? 0 : f.size, at + 1);
    dir.writeUInt8(0, at + 2);   // 调色板颜色数
    dir.writeUInt8(0, at + 3);   // 保留
    dir.writeUInt16LE(1, at + 4); // planes
    dir.writeUInt16LE(32, at + 6); // bit count
    dir.writeUInt32LE(f.png.length, at + 8);
    dir.writeUInt32LE(offset, at + 12);
    offset += f.png.length;
  });
  return Buffer.concat([header, dir, ...frames.map((f) => f.png)]);
}

async function main() {
  fs.mkdirSync(CACHE, { recursive: true });
  fs.mkdirSync(path.dirname(OUT), { recursive: true });
  const svg = fs.readFileSync(SVG, 'utf8').replace(/width="64"\s+height="64"/, 'width="100%" height="100%"');
  const html = `<!doctype html><html><head><meta charset="utf-8"><style>
    html,body{margin:0;padding:0;width:100%;height:100%;background:transparent;overflow:hidden}
    svg{display:block;width:100%;height:100%;image-rendering:pixelated}
  </style></head><body>${svg}</body></html>`;
  const tempHtml = path.join(CACHE, 'icon.html');
  fs.writeFileSync(tempHtml, html, 'utf8');

  const edge = spawn(edgePath(), [
    '--headless=new', `--remote-debugging-port=${PORT}`, `--user-data-dir=${CACHE}`,
    '--remote-allow-origins=*', '--no-first-run', '--no-default-browser-check',
    '--hide-scrollbars', 'about:blank',
  ], { stdio: 'ignore' });
  edge.on('error', () => {});
  const cleanup = () => { try { spawnSync('taskkill', ['/PID', String(edge.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* ignore */ } };
  process.on('exit', cleanup);
  try {
    let wsUrl = '';
    for (let i = 0; i < 100; i++) {
      try {
        const r = await fetch(`http://127.0.0.1:${PORT}/json/version`);
        if (r.ok) { wsUrl = (await r.json()).webSocketDebuggerUrl; break; }
      } catch { /* 等待 */ }
      await sleep(200);
    }
    if (!wsUrl) throw new Error('Edge DevTools 未就绪');
    const cdp = new CDP(wsUrl);
    await cdp.open();
    const { targetId } = await cdp.send('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await cdp.send('Target.attachToTarget', { targetId, flatten: true });
    await cdp.send('Page.enable', {}, sessionId);
    // omitBackground 在部分 Edge 版本上仍会给出白底：显式把默认背景改成全透明
    await cdp.send('Emulation.setDefaultBackgroundColorOverride',
      { color: { r: 0, g: 0, b: 0, a: 0 } }, sessionId);
    await cdp.send('Page.navigate', { url: 'file:///' + tempHtml.replace(/\\/g, '/') }, sessionId);
    await sleep(700);

    const frames = [];
    for (const size of SIZES) {
      await cdp.send('Emulation.setDeviceMetricsOverride',
        { width: size, height: size, deviceScaleFactor: 1, mobile: false }, sessionId);
      await sleep(80);
      const shot = await cdp.send('Page.captureScreenshot',
        { format: 'png', omitBackground: true, fromSurface: true, captureBeyondViewport: false }, sessionId);
      frames.push({ size, png: Buffer.from(shot.data, 'base64') });
    }
    cdp.close();
    fs.writeFileSync(OUT, buildIco(frames));
    console.log(`已生成 resources/app.ico（${SIZES.join('/')} px，来源 ${path.relative(WIN, SVG)}）`);
  } finally {
    cleanup();
  }
}

main().catch((e) => { console.error('图标生成失败：', e.message); process.exitCode = 1; });
