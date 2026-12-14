/**
 * GitHub releases 源（7zip / fcl / axolotl）—— 经 gh-proxy 列 releases + 下载 assets，
 * 上传 139 云盘，写 R2 段。增量：state 记录已同步的 <tag>/<asset>。
 */
import fs from 'node:fs';
import path from 'node:path';
import { config, DL_DIR, DATA_DIR } from '../config.mjs';
import { fetchTimeout, withRetry, pool } from '../util.mjs';
import { publishFile, listCloudFiles } from '../pan.mjs';
import { readUnified, writeUnified } from '../r2.mjs';
import { setProgress, clearProgress } from '../progress.mjs';

function apiBase(repo) { return `${config.ghProxy}/https://api.github.com/repos/${repo}/releases`; }
function dlUrl(repo, tag, name) {
  return `${config.ghProxy}/https://github.com/${repo}/releases/download/${encodeURIComponent(tag)}/${encodeURIComponent(name)}`;
}

async function fetchPage(repo, perPage, page) {
  const headers = { 'User-Agent': 'mc-autosync', Accept: 'application/vnd.github+json' };
  if (config.githubToken) headers.Authorization = `Bearer ${config.githubToken}`;
  const raw = await withRetry(async () => {
    const res = await fetchTimeout(`${apiBase(repo)}?per_page=${perPage}&page=${page}`, { headers }, 120000);
    if (!res.ok) throw new Error(`GitHub releases HTTP ${res.status}`);
    return await res.text();
  }, 3, 1200);
  return JSON.parse(raw);
}

/**
 * 取 releases，最多看 want 个（limit）。
 * want 为 Infinity 表示要全量：一直翻页到取完。
 * GitHub 单页最多 100，且每页都会带 assets，所以用 30/页，避免单次响应过大。
 */
async function fetchReleases(repo, want = 30) {
  const perPage = 30;
  const cap = Number.isFinite(want) ? want : Infinity;
  const out = [];
  for (let page = 1; page <= 1000; page++) {
    const arr = await fetchPage(repo, perPage, page);
    if (!Array.isArray(arr) || !arr.length) break;
    out.push(...arr);
    if (out.length >= cap) break;
    if (arr.length < perPage) break;
  }
  return Number.isFinite(cap) ? out.slice(0, cap) : out;
}

/** 下载到暂存（.part 断点续传）+ 进度上报 */
async function download(url, dest, size, label = '', source = '') {
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (fs.existsSync(dest) && (!size || fs.statSync(dest).size === size)) return dest;
  const part = `${dest}.part`;
  let start = fs.existsSync(part) ? fs.statSync(part).size : 0;
  if (size && start === size) { fs.renameSync(part, dest); return dest; }
  const started = Date.now();
  let lastReport = 0;
  const total = size || 0;
  const report = (done, force = false) => {
    const now = Date.now();
    if (!force && now - lastReport < 1000) return;
    lastReport = now;
    const sec = Math.max(0.001, (now - started) / 1000);
    setProgress(label || dest, {
      source, name: label || dest,
      done, total, connections: 1, speed: total ? Math.round(done / sec) : 0,
    });
  };
  try {
    for (let attempt = 0; attempt < 4; attempt++) {
      const headers = start > 0 ? { Range: `bytes=${start}-` } : {};
      const res = await fetchTimeout(url, { headers }, 120000);
      if (!res.ok && res.status !== 206) throw new Error(`下载 HTTP ${res.status}: ${url}`);
      const ws = fs.createWriteStream(part, { flags: start > 0 && res.status === 206 ? 'a' : 'w' });
      try {
        for await (const chunk of res.body) {
          if (!ws.write(chunk)) await new Promise((r) => ws.once('drain', r));
          start += chunk.length;
          report(start);
        }
        await new Promise((resolve, reject) => { ws.end(resolve); ws.on('error', reject); });
      } catch (e) {
        ws.destroy();
        start = fs.existsSync(part) ? fs.statSync(part).size : 0;
        if (attempt === 3) throw e;
        continue;
      }
      start = fs.statSync(part).size;
      report(start, true);
      if (!size || start >= size) break;
    }
    if (size && start < size) throw new Error(`下载不完整 ${start}/${size}`);
    fs.renameSync(part, dest);
    return dest;
  } finally {
    clearProgress(label || dest);
  }
}

function statePath(id) { return path.join(DATA_DIR, `${id}-state.json`); }
function readState(id) {
  try { return JSON.parse(fs.readFileSync(statePath(id), 'utf8')); } catch { return { done: {}, errors: [] }; }
}
function saveState(id, s) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.writeFileSync(statePath(id), JSON.stringify(s, null, 2), 'utf8');
}

/**
 * @param {object} opts { id, repo, folder, limit, r2Section, link, maxMs }
 *   r2Section 为空则只上传、不写 R2（如 7zip）。
 *   link='mobile' 时 R2 存 { type:'mobile-cloud', data:{ size, file_id } }（launcher 用 file_id 换直链），
 *   link='share' 时存分享 URL。本函数不建分享，分享只由 mcbe/mcpc 夸克源创建。
 *   maxMs > 0 时限制本次最多跑多久（超大源如 llama.cpp 每天只推进一段，state 续跑）。
 */
export async function syncGithubSource(opts) {
  const {
    id, repo, folder, limit = 3, r2Section = null, link = 'mobile',
    maxMs = 0, concurrency = 1,
  } = opts;
  const state = readState(id);
  const releases = await fetchReleases(repo, limit);
  const t0 = Date.now();
  const deadline = maxMs > 0 ? t0 + maxMs : 0;
  const expired = () => deadline > 0 && Date.now() > deadline;
  const updates = [];

  // 展平为「资产任务」再并发跑；每个 tag 的云盘列表只取一次。
  const tasks = [];
  for (const rel of releases) {
    const tag = rel.tag_name;
    const date = (rel.published_at || '').slice(0, 10);
    for (const a of rel.assets || []) {
      const key = `${tag}/${a.name}`;
      if (state.done[key] && state.done[key].size === a.size) continue;
      tasks.push({ tag, date, name: a.name, size: a.size, key });
    }
  }
  const cloudCache = new Map();
  const cloudFor = (tag) => {
    if (!cloudCache.has(tag)) {
      const cloudFolder = `${folder}/${tag}`;
      cloudCache.set(tag, listCloudFiles(cloudFolder)
        .then((items) => new Map(items.map((o) => [o.name, o])))
        .catch((e) => {
          console.warn(`  [${id}] 列云盘 ${cloudFolder} 失败，按需下载：${e.message}`);
          return new Map();
        }));
    }
    return cloudCache.get(tag);
  };

  let stopped = false;
  await pool(tasks, Math.max(1, concurrency), async (t) => {
    if (stopped) return;
    if (expired()) {
      stopped = true;
      console.log(`  [${id}] 本次时间预算用完，剩余下次继续（state 续跑）`);
      return;
    }
    const { tag, date, name, size, key } = t;
    if (state.done[key] && state.done[key].size === size) return;
    const cloudFolder = `${folder}/${tag}`;
    const dest = path.join(DL_DIR, id, tag, name);
    try {
      const cloudFiles = await cloudFor(tag);
      const exist = cloudFiles.get(name);
      if (exist && Number(exist.size) === size) {
        fs.rmSync(dest, { force: true });
        fs.rmSync(`${dest}.part`, { force: true });
        state.done[key] = { at: new Date().toISOString(), size, date, url: '' };
        updates.push({
          tag, name, size, date, skipped: true, url: '', fileId: exist.id,
          link: link === 'mobile'
            ? { type: 'mobile-cloud', data: { size: Number(size) || 0, file_id: String(exist.id) } }
            : '',
        });
        saveState(id, state);
        return;
      }
      await download(dlUrl(repo, tag, name), dest, size, `${id} · ${tag}/${name}`, id);
      const pub = await publishFile(dest, cloudFolder, name, { share: false });
      fs.rmSync(dest, { force: true });
      state.done[key] = { at: new Date().toISOString(), size, date, url: pub.url };
      updates.push({
        tag, name, size, date, skipped: pub.skipped, url: pub.url, fileId: pub.id,
        link: link === 'mobile'
          ? { type: 'mobile-cloud', data: { size: Number(size) || pub.size || 0, file_id: String(pub.id) } }
          : pub.url,
      });
      saveState(id, state);
    } catch (e) {
      state.errors = state.errors || [];
      state.errors.push({ key, message: e.message, at: new Date().toISOString() });
      saveState(id, state);
    }
  });

  if (updates.length && r2Section) {
    const raw = await readUnified();
    const data = raw || { v: 2, at: new Date().toISOString() };
    const seg = data[r2Section] || { _source: `https://api.github.com/repos/${repo}/releases` };
    for (const u of updates) {
      const entry = seg[u.tag] || { size: 0, downloads: {}, date: '' };
      entry.downloads[u.name] = u.link;
      entry.size = Object.values(entry.downloads).reduce(
        (sum, l) => sum + (Number(l?.data?.size) || 0), 0,
      );
      entry.date = entry.date || u.date || '';
      seg[u.tag] = entry;
    }
    data[r2Section] = seg;
    data.at = new Date().toISOString();
    await writeUnified(data);
  }

  return { id, updates, ms: Date.now() - t0 };
}
