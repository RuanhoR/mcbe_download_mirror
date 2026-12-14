/**
 * 夸克分享源（mcbe apk / mcpc）—— 用 qaiu.top 解析直链，下载后上传 139，
 * 按文件名反推版本/架构，写 R2 对应段。增量：state 记录已处理的直链签名。
 *
 * 分享链接来源：
 *   1) config.json 的 quarkShares: [{ url, target: 'mcbe'|'mcpc' }]
 *   2) 浏览器从 mcappx.com 抓到的新分享（由 checkMcappx 提供）
 */
import fs from 'node:fs';
import path from 'node:path';
import { config, DATA_DIR, DL_DIR } from '../config.mjs';
import { resolveQuark } from '../qaiu.mjs';
import { multiDownload } from '../multidl.mjs';
import { publishFile, listCloudFiles, openPan, shareFile } from '../pan.mjs';
import { readUnified, writeUnified } from '../r2.mjs';
import { fmtSize } from '../util.mjs';

const STATE = path.join(DATA_DIR, 'quark-state.json');

function readState() {
  try { return JSON.parse(fs.readFileSync(STATE, 'utf8')); } catch { return { done: {}, errors: [] }; }
}
function saveState(s) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.writeFileSync(STATE, JSON.stringify(s, null, 2), 'utf8');
}

/** 从文件名解析版本与架构 */
export function parseName(name) {
  const n = String(name || '');
  let version = '';
  let arch = '';
  let beta = false;
  // Microsoft.MinecraftWindowsBeta_1.27.22.0_x64__8wekyb3d8bbwe.exe → 27.22 / x64
  let m = /MinecraftWindowsBeta[_-](\d+)\.(\d+)\.(\d+)\.(\d+)[_-]?(x64|x86|arm64)?/i.exec(n);
  if (m) {
    // 1.27.22.0 → 页面版本键 27.22（versionKey：去前导 1.，取 major.minor）
    const major = m[1] === '1' ? m[2] : m[1];
    version = `${major}.${m[3]}`;
    arch = (m[5] || 'x64').toLowerCase();
    beta = true;
  }
  // Minecraft PEB 1.27.0.22 v7a.apk / Minecraft PE 1.26.66.1 v8a.apk
  if (!version) {
    m = /Minecraft\s+PE(B)?\s+([\d.]+)\s+(v7a|v8a)/i.exec(n);
    if (m) {
      beta = Boolean(m[1]);
      // 1.27.0.22 → 27.0；1.26.66.1 → 26.66
      const parts = m[2].split('.');
      version = parts.length >= 3 ? `${parts[0] === '1' ? parts[1] : parts[0]}.${parts[2]}` : m[2];
      version = version.replace(/^1\./, '');
      arch = m[3].toLowerCase() === 'v8a' ? 'arm64-v8a' : 'armeabi-v7a';
    }
  }
  // 兜底：任意 1.27.0.22 / 27.0.22
  if (!version) {
    m = /(?:^|[^\d])1?\.?(\d{2})\.(\d{1,3})(?:\.(\d+))?/.exec(n);
    if (m) version = `${m[1]}.${m[2]}`;
  }
  return { version, arch, beta, name: n };
}

/** 处理一个夸克分享：解析→下载→上传→返回元数据（不写 R2） */
export async function processQuarkShare(shareUrl, { target = 'mcpc', force = false } = {}) {
  const state = readState();
  const info = await resolveQuark(shareUrl);
  const sig = `${target}:${info.fileId || info.fileName}:${info.size}`;
  if (!force && state.done[sig] && state.done[sig].size === info.size && state.done[sig].url) {
    return { skipped: true, sig, info };
  }
  const parsed = parseName(info.fileName);
  const folder = target === 'mcbe'
    ? `mcbe/phone/${parsed.arch === 'arm64-v8a' ? 'v8a' : 'v7a'}${parsed.beta ? '/beta' : ''}`
    : 'mcbe/pc';
  const dest = path.join(DL_DIR, 'quark', parsed.version || 'misc', info.fileName);
  // 云盘预检：同尺寸文件已存在就不下载、不上传（只补 state，R2 不动）
  let cloudFiles = [];
  try { cloudFiles = await listCloudFiles(folder); } catch { /* 列目录失败则照常下载 */ }
  const hit = cloudFiles.find((o) => o.name === info.fileName && Number(o.size) === info.size)
    || cloudFiles.find((o) => o.name.toLowerCase() === info.fileName.toLowerCase() && Number(o.size) === info.size);
  if (hit) {
    fs.rmSync(dest, { force: true });
    fs.rmSync(`${dest}.part`, { force: true });
    // 云盘已有：不下载、不上传，但仍建/取分享链接并照常写 R2
    const api = await openPan();
    const sh = await shareFile(api, hit, info.fileName);
    const url = sh.url || '';
    state.done[sig] = { at: new Date().toISOString(), size: info.size, url, target, fileId: hit.id };
    saveState(state);
    return { skipped: false, sig, info, parsed, folder, cloudOnly: true, pub: { url, id: hit.id, size: info.size } };
  }
  if (!fs.existsSync(dest) || fs.statSync(dest).size !== info.size) {
    await multiDownload(info.directLink, dest, {
      connections: 32, size: info.size, label: info.fileName, source: target,
      refresh: async () => (await resolveQuark(shareUrl)).directLink,
    });
  }
  const pub = await publishFile(dest, folder, info.fileName);
  state.done[sig] = { at: new Date().toISOString(), size: info.size, url: pub.url, target };
  saveState(state);
  return { skipped: false, sig, info, parsed, pub, folder };
}
/** 同步配置的夸克分享列表到 R2 */
export async function syncQuarkShares(shares = config.quarkShares || []) {
  const t0 = Date.now();
  const updates = [];

  // 文件夹级云盘缓存：同一目录只列一次
  const folderCache = new Map();
  async function getCloudFiles(folder) {
    if (!folderCache.has(folder)) {
      folderCache.set(folder, listCloudFiles(folder).catch((e) => {
        console.warn(`  [quark] 列云盘 ${folder} 失败：${e.message}`);
        return [];
      }));
    }
    return folderCache.get(folder);
  }

  for (const s of shares) {
    const url = typeof s === 'string' ? s : s.url;
    const target = (typeof s === 'object' && s.target) || 'mcpc';
    if (!url) continue;
    let r;
    try {
      r = await processQuarkShare(url, { target, force: false });
    } catch (e) {
      updates.push({ ok: false, url, error: e.message });
      continue;
    }
    if (r.skipped) { updates.push({ ok: true, skipped: true, name: r.info.fileName }); continue; }
    const { parsed, pub, info } = r;
    const raw = await readUnified();
    const data = raw || { v: 2, at: new Date().toISOString() };
    const segKey = target === 'mcbe' ? 'mcbe' : 'mcpc';
    const seg = data[segKey] || { _source: '' };
    const v = parsed.version;
    if (v) {
      const entry = seg[v] || { size: 0, downloads: {}, date: (info.createTime || '').slice(0, 10) };
      const key = parsed.arch || 'x64';
      entry.downloads[key] = pub.url;
      entry.size = Math.max(Number(entry.size) || 0, info.size);
      seg[v] = entry;
      data[segKey] = seg;
      // share.plugins 同步（download_link 读这里）
      data.share = data.share || {};
      data.share.plugins = data.share.plugins || {};
      data.share.plugins.mcbe = data.share.plugins.mcbe || {};
      const plug = target === 'mcbe'
        ? (data.share.plugins.mcbe.phone = data.share.plugins.mcbe.phone || {})
        : (data.share.plugins.mcbe.pc = data.share.plugins.mcbe.pc || {});
      (plug[v] = plug[v] || {})[parsed.arch || 'x64'] = pub.url;
    }
    data.at = new Date().toISOString();
    await writeUnified(data);
    updates.push({ ok: true, skipped: false, name: info.fileName, version: v, url: pub.url, size: info.size });
  }
  return { id: 'quark', updates, ms: Date.now() - t0 };
}
