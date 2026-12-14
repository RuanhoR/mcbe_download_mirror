/**
 * 上游直连同步（mcbe / mcpc），不依赖浏览器：
 *
 *   mcbe：cf-worker-api 的 /mcdownload/sync/check 找出「上游有包、移动云盘还没镜像」
 *         的版本 × 架构，再从 MCARC（api.mcarc.top）取夸克链接，qaiu 解析直链。
 *   mcpc：sync/check 的 win 报告 + mcappx 上游（data.mcappx.com/v2/bedrock.json）参考，
 *         下载链接走 cf-worker-api 的 download_link（其后端整合了 mcappx / 123 / 139）。
 *
 * 下载 → 传 139 → 建分享（只有 mcbe / mcpc 建）→ 写 R2 mcbe/mcpc 段 +
 * share.plugins.mcbe.phone|pc（sync/check 的镜像判定就读这里）。
 */
import fs from 'node:fs';
import path from 'node:path';
import { config, DL_DIR } from '../config.mjs';
import { resolveQuark } from '../qaiu.mjs';
import { multiDownload } from '../multidl.mjs';
import { publishFile } from '../pan.mjs';
import { discoverMcappx } from './mcappx.mjs';
import { syncQuarkShares } from './quark.mjs';
import { closeBrowser } from '../browser.mjs';
import { readUnified, writeUnified } from '../r2.mjs';
import { fetchTimeout, withRetry } from '../util.mjs';

const MCARC_ARCH = { 'arm64-v8a': 'ARMv8', 'armeabi-v7a': 'ARMv7' };

function api(pathname) {
  return `${String(config.apiBase).replace(/\/+$/, '')}${pathname}`;
}

async function getJson(url, timeout = 30000) {
  return withRetry(async () => {
    const res = await fetchTimeout(url, {
      headers: { 'User-Agent': 'mc-autosync', Accept: 'application/json' },
    }, timeout);
    const text = await res.text();
    if (!res.ok) throw new Error(`HTTP ${res.status} ${url}: ${text.slice(0, 120)}`);
    try { return JSON.parse(text); } catch { throw new Error(`非 JSON ${url}: ${text.slice(0, 120)}`); }
  }, 3, 1000);
}

async function postMcarc(route, body) {
  return withRetry(async () => {
    const res = await fetchTimeout(`${String(config.mcarcBase).replace(/\/+$/, '')}${route}`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/x-www-form-urlencoded',
        'User-Agent': 'curl/8.21.0',
        Accept: '*/*',
      },
      body,
    }, 20000);
    const text = await res.text();
    let json;
    try { json = JSON.parse(text); } catch { throw new Error(`MCARC ${route} 非 JSON: ${text.slice(0, 120)}`); }
    if (json.status !== 200) throw new Error(`MCARC ${route} status=${json.status}`);
    return json;
  }, 3, 1200);
}

/** 页面版本组（'26.60' / '1.21' / '27.x'）→ MCARC query major（'26.x' / '1.21.x' / '27.x'） */
function toMajor(tab) {
  const t = String(tab || '').trim();
  if (/^\d+(\.\d+)?\.x$/.test(t)) return t;
  const m = /^(\d+)\.(\d+)$/.exec(t);
  if (!m) return null;
  return Number(m[1]) >= 26 ? `${m[1]}.x` : `${m[1]}.${m[2]}.x`;
}

/** 从 MCARC item.link 里取某架构的夸克链接（优先「夸克网盘」，其次其它夸克来源） */
function mcarcQuarkUrl(item, archKey) {
  const link = item?.link;
  if (!link || typeof link !== 'object') return '';
  const names = Object.keys(link);
  const ordered = [...names.filter((n) => /夸克/.test(n)), ...names.filter((n) => !/夸克/.test(n))];
  for (const n of ordered) {
    const u = link[n] && link[n][archKey];
    if (typeof u === 'string' && /pan\.quark\.cn\/s\//.test(u)) return u;
  }
  return '';
}

function pickQuark(downloads) {
  const list = Array.isArray(downloads) ? downloads : [];
  const q = list.find((d) => d && /pan\.quark\.cn\/s\//.test(String(d.url)));
  return q?.url || '';
}

/** MCARC get_link：短链 → openlist 地址 */
async function getOpenlistLink(sLink) {
  if (!sLink) return '';
  const j = await postMcarc('/get_link', `s_link=${encodeURIComponent(sLink)}`);
  const list = Array.isArray(j.message) ? j.message : [];
  return typeof list[0]?.o_link === 'string' ? list[0].o_link : '';
}

/** openlist 地址 → 请求一次拿 302 的真链 */
async function resolve302(oLink) {
  const res = await fetch(oLink, { redirect: 'manual', headers: { 'User-Agent': 'Mozilla/5.0' } });
  if (res.status !== 302 && res.status !== 301) throw new Error(`openlist 302 失败：HTTP ${res.status}`);
  const loc = res.headers.get('location');
  if (!loc) throw new Error('openlist 302 没有 Location');
  // 取消响应体
  try { await res.body?.cancel(); } catch { /* ignore */ }
  return loc;
}

/** 从 endyun / OneDrive 短链里取 s_link（/s/ 后最后一段） */
function shortCode(url) {
  const m = /\/s\/([^/?#]+)/.exec(String(url || ''));
  return m ? decodeURIComponent(m[1]) : '';
}

/** 找出上游未镜像的 mcbe 版本×架构，逐个下载→云盘→分享→写 R2 */
export async function syncMcbeFromApi() {
  const t0 = Date.now();
  const check = await getJson(api('/mcdownload/sync/check?platform=mcbe&download-way=mobile-cloud&limit=1000'));
  const report = check?.data?.mcbe;
  const unsynced = Array.isArray(report?.unsynced) ? report.unsynced : [];
  const updates = [];
  if (!unsynced.length) return { id: 'mcbe', updates, ms: Date.now() - t0 };

  // 查询组：R2 share.majors + 上游最新组
  const data0 = await readUnified();
  const majors = new Set();
  for (const m of data0?.share?.majors || []) {
    const q = toMajor(m);
    if (q) majors.add(q);
  }
  const latest = toMajor(String(report?.latestMajor || '').replace(/\.x$/, ''));
  if (latest) majors.add(latest);

  // MCARC 拉全部候选版本（version / version_all 双键）
  const byVersion = new Map();
  for (const q of majors) {
    try {
      const j = await postMcarc('/get_version', `v=${encodeURIComponent(q)}`);
      const list = Array.isArray(j.message) ? j.message : [];
      for (const item of list) {
        for (const k of [item.version, item.version_all]) {
          if (k && !byVersion.has(k)) byVersion.set(k, item);
        }
      }
    } catch (e) {
      console.warn(`  [mcbe] MCARC ${q} 失败：${e.message}`);
    }
  }
  console.log(`  [mcbe] 未同步 ${unsynced.length} 项，MCARC 候选 ${byVersion.size} 个版本`);

  for (const u of unsynced) {
    const label = `${u.version}/${u.arch}`;
    const archKey = MCARC_ARCH[u.arch];
    try {
      const item = byVersion.get(u.version) || byVersion.get(u.version_all);
      const links = item?.link || {};
      const dest = path.join(DL_DIR, 'mcapi', 'mcbe', u.version, u.arch, `${u.version}-${u.arch}.apk`);
      let fileName = '';
      let size = 0;

      // 优先 MCARC get_link：OneDrive/endyun 短链 → openlist → 302 → 真链（64 并发直连，不走 a.p.z）
      let done = false;
      const od = links.OneDrive?.[archKey];
      const code = shortCode(od);
      if (code) {
        try {
          const oLink = await getOpenlistLink(code);
          if (oLink) {
            fileName = decodeURIComponent(oLink.split('/').pop() || '');
            if (fs.existsSync(dest) && fileName && path.basename(dest) !== fileName) {
              const renamed = path.join(path.dirname(dest), fileName);
              if (fs.existsSync(renamed)) fs.rmSync(dest, { force: true });
              else fs.renameSync(dest, renamed);
            }
            const target = fileName ? path.join(path.dirname(dest), fileName) : dest;
            let realUrl = await resolve302(oLink);
            await multiDownload(realUrl, target, {
              connections: 64, label: fileName || label, source: 'mcbe',
              refresh: async () => { realUrl = await resolve302(oLink); return realUrl; },
            });
            const pub = await publishFile(target, u.folder, fileName || path.basename(target), { share: true });
            fs.rmSync(target, { force: true });
            size = pub.size;
            updates.push({
              ok: true, name: fileName || label, version: u.version, arch: u.arch,
              beta: u.beta === true, date: u.date || '', size, url: pub.url, folder: u.folder,
            });
            done = true;
          }
        } catch (e) {
          console.warn(`  [mcbe] ${label} MCARC openlist 失败：${e.message}`);
        }
      }

      // 没有 endyun 短链时，用 MCARC 里的夸克链接 → qaiu 解析（重试 3 次）→ 32 并发
      if (!done) {
        const quark = mcarcQuarkUrl(item, archKey);
        if (!quark) throw new Error('MCARC 没有可用链接');
        const info = await resolveQuark(quark);
        fileName = info.fileName || path.basename(dest);
        const target = path.join(path.dirname(dest), fileName);
        await multiDownload(info.directLink, target, {
          connections: 32, size: info.size, label: fileName, source: 'mcbe',
          refresh: async () => (await resolveQuark(quark)).directLink,
        });
        const pub = await publishFile(target, u.folder, fileName, { share: true });
        fs.rmSync(target, { force: true });
        updates.push({
          ok: true, name: fileName, version: u.version, arch: u.arch,
          beta: u.beta === true, date: u.date || '', size: pub.size, url: pub.url, folder: u.folder,
        });
      }
    } catch (e) {
      updates.push({ ok: false, name: label, version: u.version, arch: u.arch, error: e.message });
    }
  }

  await writeMcbe(updates);
  return { id: 'mcbe', updates, ms: Date.now() - t0 };
}

async function writeMcbe(updates) {
  const ok = updates.filter((u) => u.ok && u.url);
  if (!ok.length) return;
  const raw = await readUnified();
  const data = raw || { v: 2, at: new Date().toISOString() };
  data.mcbe = data.mcbe || {};
  data.share = data.share || {};
  data.share.plugins = data.share.plugins || {};
  data.share.plugins.mcbe = data.share.plugins.mcbe || {};
  const phone = (data.share.plugins.mcbe.phone = data.share.plugins.mcbe.phone || {});
  for (const u of ok) {
    const entry = data.mcbe[u.version] || { size: 0, downloads: {}, date: u.date || '' };
    entry.downloads = entry.downloads || {};
    entry.downloads[u.arch] = u.url;
    entry.size = Math.max(Number(entry.size) || 0, Number(u.size) || 0);
    if (u.beta) entry.beta = true;
    if (!entry.date && u.date) entry.date = u.date;
    data.mcbe[u.version] = entry;
    (phone[u.version] = phone[u.version] || {})[u.arch] = u.url;
  }
  data.at = new Date().toISOString();
  data.share.updatedAt = data.at;
  await writeUnified(data);
}

/** 找出上游未镜像的 mcpc 版本×架构，下载链接走 cf-worker-api download_link */
export async function syncMcpcFromApi() {
  const t0 = Date.now();
  // mcappx 用浏览器直接抓 mcappx.com 页面拿 pan.quark.cn 链接；不从 a.p.z 拉。
  let shares = [];
  let lastErr = null;
  for (let attempt = 1; attempt <= 3; attempt++) {
    try {
      // 每次都用全新浏览器，避免上一次导航崩溃后复用坏实例
      await closeBrowser();
      shares = await discoverMcappx(2);
      lastErr = null;
      break;
    } catch (e) {
      lastErr = e;
      console.warn(`  [mcpc] 浏览器发现第 ${attempt}/3 次失败：${e.message}`);
      await new Promise((r) => setTimeout(r, attempt * 2000));
    } finally {
      await closeBrowser();
    }
  }
  if (lastErr) {
    return { id: 'mcpc', updates: [{ ok: false, name: 'mcappx 发现', error: lastErr.message }], ms: Date.now() - t0 };
  }
  console.log(`  [mcpc] 浏览器发现 ${shares.length} 条分享`);
  if (!shares.length) return { id: 'mcpc', updates: [], ms: Date.now() - t0 };

  const result = await syncQuarkShares(shares.map((s) => ({ url: s.url, target: 'mcpc' })));
  return { id: 'mcpc', updates: result.updates || [], ms: Date.now() - t0 };
}

async function writeMcpc(updates) {
  const ok = updates.filter((u) => u.ok && u.url);
  if (!ok.length) return;
  const raw = await readUnified();
  const data = raw || { v: 2, at: new Date().toISOString() };
  data.mcpc = data.mcpc || {};
  data.share = data.share || {};
  data.share.plugins = data.share.plugins || {};
  data.share.plugins.mcbe = data.share.plugins.mcbe || {};
  const pc = (data.share.plugins.mcbe.pc = data.share.plugins.mcbe.pc || {});
  for (const u of ok) {
    const entry = data.mcpc[u.version] || { size: 0, downloads: {}, date: u.date || '' };
    entry.downloads = entry.downloads || {};
    entry.downloads[u.arch] = u.url;
    entry.size = Math.max(Number(entry.size) || 0, Number(u.size) || 0);
    if (!entry.date && u.date) entry.date = u.date;
    data.mcpc[u.version] = entry;
    (pc[u.version] = pc[u.version] || {})[u.arch] = u.url;
  }
  data.at = new Date().toISOString();
  data.share.updatedAt = data.at;
  await writeUnified(data);
}
