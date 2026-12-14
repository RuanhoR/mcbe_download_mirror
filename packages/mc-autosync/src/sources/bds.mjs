/**
 * BDS（Bedrock Dedicated Server）同步：官方 CDN（经 apiBase 代理）→ 本地暂存 → 139 云盘
 * `mcbe/mcbe-bds/bin-{win,linux}[-preview]` → 写 R2 `bds` 段（v2 对象格式）。
 *
 * 版本清单来自 Bedrock-OSS/BDS-Versions 的 versions.json；只判断「有哪些版本」。
 * 云盘里已有的同名包直接跳过（开跑列一次目录为准），只补缺失的。
 * 不建分享（只有 mcbe / mcpc 建分享）。
 */
import fs from 'node:fs';
import path from 'node:path';
import { config, DL_DIR } from '../config.mjs';
import { publishFile, listCloudFiles, openPan } from '../pan.mjs';
import { readUnified, writeUnified } from '../r2.mjs';
import { fetchTimeout, sleep, pool } from '../util.mjs';
import { setProgress, clearProgress } from '../progress.mjs';

const CDN_ROOT = 'https://www.minecraft.net/bedrockdedicatedserver';
const VERSIONS_URL = 'https://raw.githubusercontent.com/Bedrock-OSS/BDS-Versions/main/versions.json';
const UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36';

const PLATFORMS = [
  { id: 'win', sourceKey: 'windows', stable: 'mcbe/mcbe-bds/bin-win', preview: 'mcbe/mcbe-bds/bin-win-preview' },
  { id: 'linux', sourceKey: 'linux', stable: 'mcbe/mcbe-bds/bin-linux', preview: 'mcbe/mcbe-bds/bin-linux-preview' },
];

const DRY = /^(1|true|yes)$/i.test(String(process.env.BDS_DRY_RUN || ''));
const FLOOR = process.env.BDS_FLOOR || '1.21.0';

function apiRoot() {
  return String(config.apiBase).replace(/\/+$/, '');
}

/* ---------------- 版本比较 ---------------- */

function verTuple(v) {
  return String(v).split('.').map((n) => Number.parseInt(n, 10) || 0);
}
function verGte(a, b) {
  const ta = verTuple(a);
  const tb = verTuple(b);
  const len = Math.max(ta.length, tb.length);
  for (let i = 0; i < len; i++) {
    const x = ta[i] ?? 0;
    const y = tb[i] ?? 0;
    if (x !== y) return x > y;
  }
  return true;
}
function verCmpDesc(a, b) {
  const ta = verTuple(a);
  const tb = verTuple(b);
  const len = Math.max(ta.length, tb.length);
  for (let i = 0; i < len; i++) {
    const x = ta[i] ?? 0;
    const y = tb[i] ?? 0;
    if (x !== y) return y - x;
  }
  return 0;
}

/* ---------------- 清单 ---------------- */

async function fetchVersions() {
  const jsdelivr = VERSIONS_URL.replace(
    /^https:\/\/raw\.githubusercontent\.com\/([^/]+)\/([^/]+)\/([^/]+)\//,
    'https://cdn.jsdelivr.net/gh/$1/$2@$3/',
  );
  const mirrors = [VERSIONS_URL, `${apiRoot()}/${VERSIONS_URL}`, jsdelivr];
  let lastErr = null;
  for (const url of mirrors) {
    for (let attempt = 1; attempt <= 2; attempt++) {
      try {
        const res = await fetchTimeout(url, { headers: { 'User-Agent': UA } }, 20000);
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return await res.json();
      } catch (e) {
        lastErr = e;
        await sleep(attempt * 1000);
      }
    }
  }
  throw lastErr || new Error('versions.json 拉取失败');
}

function buildPlan(versions) {
  const stableAll = new Set();
  for (const p of PLATFORMS) for (const v of versions[p.sourceKey]?.versions || []) stableAll.add(v);
  const betaSet = new Set();
  for (const p of PLATFORMS) for (const v of versions[p.sourceKey]?.preview_versions || []) {
    if (!stableAll.has(v)) betaSet.add(v);
  }
  const plan = [];
  for (const p of PLATFORMS) {
    const src = versions[p.sourceKey] || {};
    for (const ver of src.versions || []) {
      if (verGte(ver, FLOOR)) plan.push({ plat: p.id, ver, preview: false });
    }
    for (const ver of src.preview_versions || []) {
      if (betaSet.has(ver) && verGte(ver, FLOOR)) plan.push({ plat: p.id, ver, preview: true });
    }
  }
  return { plan, betaSet };
}

/* ---------------- 官方 CDN ---------------- */

function officialUrl(plat, ver, preview) {
  const p = PLATFORMS.find((x) => x.id === plat) || PLATFORMS[0];
  const binDir = preview ? p.preview : p.stable;
  const bin = binDir.split('/').pop();
  return `${apiRoot()}/${CDN_ROOT}/${bin}/bedrock-server-${ver}.zip`;
}

function headerDate(value) {
  if (!value) return '';
  const t = Date.parse(value);
  return Number.isFinite(t) ? new Date(t).toISOString().slice(0, 10) : '';
}

function connectGate(ms = 60000) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(new Error('连接超时')), ms);
  return { signal: ctrl.signal, done: () => clearTimeout(timer) };
}

async function headMeta(url) {
  const gate = connectGate(20000);
  let res;
  try {
    res = await fetch(url, { method: 'HEAD', headers: { 'User-Agent': UA }, signal: gate.signal });
  } finally {
    gate.done();
  }
  if (res.status === 404 || res.headers.get('x-ms-error-code') === 'BlobNotFound') return null;
  if (!res.ok) throw new Error(`HEAD HTTP ${res.status}`);
  let size = Number(res.headers.get('content-length') ?? 0) || 0;
  if (!size) {
    const g2 = connectGate(20000);
    try {
      const r = await fetch(url, { headers: { 'User-Agent': UA, Range: 'bytes=0-0' }, signal: g2.signal });
      const cr = r.headers.get('content-range');
      if (cr?.includes('/')) size = Number(cr.split('/')[1]) || 0;
    } finally {
      g2.done();
    }
  }
  return {
    size,
    date: headerDate(res.headers.get('x-ms-creation-time') ?? res.headers.get('last-modified')),
  };
}

async function openStream(url, rangeFrom) {
  const gate = connectGate();
  try {
    return await fetch(url, { headers: { 'User-Agent': UA, Range: `bytes=${rangeFrom}-` }, signal: gate.signal });
  } finally {
    gate.done();
  }
}

/* ---------------- 下载（.part + Range 续传 + 停滞检测） ---------------- */

function destPath(plat, ver) {
  return path.join(DL_DIR, 'bds', `bedrock-server-${ver}.${plat}.zip`);
}

async function downloadFile(url, dest, expectSize, label = '') {
  const part = `${dest}.part`;
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (fs.existsSync(dest)) {
    const s = fs.statSync(dest).size;
    if (!expectSize || s === expectSize) return dest;
    fs.rmSync(dest, { force: true });
  }
  let offset = 0;
  try { offset = fs.statSync(part).size; } catch { offset = 0; }
  if (expectSize && offset === expectSize) {
    fs.renameSync(part, dest);
    return dest;
  }

  let res;
  try {
    res = await openStream(url, offset);
  } catch (e) {
    if (offset > 0) {
      fs.rmSync(part, { force: true });
      offset = 0;
      res = await openStream(url, 0);
    } else throw e;
  }
  if (res.status === 416) {
    fs.rmSync(part, { force: true });
    return downloadFile(url, dest, expectSize);
  }
  if (res.status !== 206 && res.status !== 200) {
    throw new Error(`下载 HTTP ${res.status}`);
  }
  if (res.status === 200 && offset > 0) offset = 0;

  let total = offset + Number(res.headers.get('content-length') ?? 0);
  const cr = res.headers.get('content-range');
  if (cr?.includes('/')) {
    const t = Number(cr.split('/')[1]);
    if (Number.isFinite(t) && t > 0) total = t;
  }

  const out = fs.createWriteStream(part, { flags: offset > 0 ? 'a' : 'w' });
  let got = offset;
  const reader = res.body.getReader();
  const started = Date.now();
  let lastReport = 0;
  const report = (force = false) => {
    if (!label) return;
    const now = Date.now();
    if (!force && now - lastReport < 1000) return;
    lastReport = now;
    const sec = Math.max(0.001, (now - started) / 1000);
    setProgress(label, {
      source: 'bds', name: label, done: got, total,
      connections: 1, speed: total ? Math.round(got / sec) : 0,
    });
  };
  try {
    for (;;) {
      let timer = null;
      const idle = new Promise((_, reject) => {
        timer = setTimeout(() => reject(new Error('下载停滞超过 180s')), 180000);
      });
      let result;
      try {
        result = await Promise.race([reader.read(), idle]);
      } finally {
        clearTimeout(timer);
      }
      if (result.done) break;
      got += result.value.length;
      if (!out.write(result.value)) await new Promise((r) => out.once('drain', r));
      report();
    }
  } finally {
    await new Promise((r) => out.end(r));
    clearProgress(label);
  }

  const size = fs.statSync(part).size;
  if (total > 0 && size !== total) throw new Error(`下载不完整: ${size}/${total}（下次续传）`);
  if (expectSize && size !== expectSize) throw new Error(`大小不符: ${size}/${expectSize}`);
  fs.renameSync(part, dest);
  return dest;
}

/* ---------------- R2 bds 段 ---------------- */

function mobileObj(item) {
  return { type: 'mobile-cloud', data: { size: Number(item.size) || 0, file_id: item.id } };
}

async function listCloud() {
  const out = {};
  for (const p of PLATFORMS) {
    for (const kind of ['stable', 'preview']) {
      const files = await listCloudFiles(p[kind]);
      out[`${p.id}/${kind}`] = new Map(files.map((f) => [f.name, f]));
    }
  }
  return out;
}

/** 按云盘现状 + 既有 R2 条目组装 bds 段（保留旧 date / 未知字段） */
async function buildBdsSection(prev, cloud) {
  const out = { _source: prev?._source || CDN_ROOT };
  const byVer = new Map();
  for (const p of PLATFORMS) {
    for (const kind of ['stable', 'preview']) {
      for (const [name, item] of cloud[`${p.id}/${kind}`]) {
        const m = /^bedrock-server-(.+)\.zip$/.exec(name);
        if (!m) continue;
        let e = byVer.get(m[1]);
        if (!e) { e = { stable: {}, preview: {} }; byVer.set(m[1], e); }
        e[kind][p.id] = item;
      }
    }
  }

  const versions = new Set([...Object.keys(prev || {}).filter((k) => k !== '_source'), ...byVer.keys()]);
  const ordered = [...versions].sort(verCmpDesc);
  const needDate = [];

  for (const ver of ordered) {
    const prevEntry = prev?.[ver] && typeof prev[ver] === 'object' ? prev[ver] : {};
    const e = byVer.get(ver);
    if (!e || (!e.stable.win && !e.stable.linux && !e.preview.win && !e.preview.linux)) {
      out[ver] = prevEntry;
      continue;
    }
    const beta = !(e.stable.win || e.stable.linux) && (e.preview.win || e.preview.linux);
    const win = e.stable.win || e.preview.win;
    const linux = e.stable.linux || e.preview.linux;
    const entry = { ...prevEntry };
    entry.size = (Number(win?.size) || 0) + (Number(linux?.size) || 0);
    entry.downloads = { ...(prevEntry.downloads || {}) };
    if (win) entry.downloads.win = mobileObj(win);
    if (linux) entry.downloads.linux = mobileObj(linux);
    if (beta) entry.beta = true;
    else delete entry.beta;
    if (!entry.date) needDate.push({ ver, beta });
    out[ver] = entry;
  }

  await pool(needDate, 4, async ({ ver, beta }) => {
    let date = '';
    try {
      date = (await headMeta(officialUrl('win', ver, beta)))?.date
        || (await headMeta(officialUrl('linux', ver, beta)))?.date
        || '';
    } catch { /* ignore */ }
    if (date && out[ver]) out[ver].date = date;
    if (!out[ver].date) out[ver].date = '';
  });

  return out;
}

async function publish(cloud) {
  const data = (await readUnified()) || { v: 2 };
  data.bds = await buildBdsSection(data.bds, cloud);
  data.at = new Date().toISOString();
  await writeUnified(data);
}

/* ---------------- 主流程 ---------------- */

export async function syncBds() {
  const t0 = Date.now();
  const versions = await fetchVersions();
  const { plan } = buildPlan(versions);
  await openPan();
  const cloud = await listCloud();

  const queue = plan.filter((t) => !cloud[`${t.plat}/${t.preview ? 'preview' : 'stable'}`]
    .has(`bedrock-server-${t.ver}.zip`));
  console.log(`  [bds] 计划 ${queue.length} 个（云盘已有 ${plan.length - queue.length} 跳过，floor=${FLOOR}）`);

  if (DRY) {
    for (const t of queue) console.log(`    待同步 ${t.plat}/${t.ver}${t.preview ? ' (preview)' : ''}`);
    return { id: 'bds', updates: [], ms: Date.now() - t0 };
  }

  const updates = [];
  await pool(queue, 2, async (t) => {
    const name = `bedrock-server-${t.ver}.zip`;
    const folder = t.preview
      ? PLATFORMS.find((p) => p.id === t.plat).preview
      : PLATFORMS.find((p) => p.id === t.plat).stable;
    const url = officialUrl(t.plat, t.ver, t.preview);
    const dest = destPath(t.plat, t.ver);
    try {
      let meta;
      try {
        meta = await headMeta(url);
      } catch (e) {
        // 520/网络抖动：临时失败，下次重试（不要误判成「上游下架」）
        updates.push({ ok: false, name: `${t.plat}/${t.ver}`, error: `HEAD 失败：${e.message}` });
        return;
      }
      if (!meta) {
        // 官方 CDN 确认 404/BlobNotFound：上游已下架，跳过而不是失败
        updates.push({ ok: true, skipped: true, retired: true, name: `${t.plat}/${t.ver}` });
        return;
      }
      await downloadFile(url, dest, meta.size, `bds · ${t.plat}/${t.ver}`);
      const pub = await publishFile(dest, folder, name, { share: false });
      fs.rmSync(dest, { force: true });
      updates.push({ ok: true, name: `${t.plat}/${t.ver}`, size: pub.size, skipped: pub.skipped });
    } catch (e) {
      updates.push({ ok: false, name: `${t.plat}/${t.ver}`, error: e.message });
    }
  });

  // 重新列云盘再发布：本轮新上传的文件必须进清单；有失败也发（云盘现状即真相）
  try {
    const cloudFinal = await listCloud();
    await publish(cloudFinal);
  } catch (e) {
    console.warn(`  [bds] R2 发布失败：${e.message}`);
  }

  const okN = updates.filter((u) => u.ok && !u.skipped).length;
  const skipN = updates.filter((u) => u.ok && u.skipped).length;
  const retiredN = updates.filter((u) => u.retired).length;
  const failN = updates.filter((u) => u.ok === false).length;
  if (updates.length) {
    console.log(`  [bds] 成功 ${okN}，跳过 ${skipN}（其中上游下架 ${retiredN}），失败 ${failN}`);
  }

  return { id: 'bds', updates, ms: Date.now() - t0 };
}
