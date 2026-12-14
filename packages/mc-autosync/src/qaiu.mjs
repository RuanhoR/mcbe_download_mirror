/**
 * lz.qaiu.top 夸克分享直链解析（实测 2026-12-12 可用）。
 *
 * 三步：
 *   1) /v2/linkInfo?url=...   确认分享、拿 downLink/apiLink/viewLink
 *   2) /v2/randomAuth?panType=QK   拿 token（有时为 null，不影响）
 *   3) /json/parser?url=...  拿 directLink + fileInfo（fileName/size/date）
 * 带 XLA_CI cookie + Referer，否则会被限流。
 */
import fs from 'node:fs';
import path from 'node:path';
import { config } from './config.mjs';
import { fetchTimeout, withRetry } from './util.mjs';

const HEADERS = () => ({
  'accept': 'application/json, text/plain, */*',
  'accept-language': 'zh-CN,zh;q=0.9,en;q=0.8',
  'cache-control': 'no-cache',
  'pragma': 'no-cache',
  'priority': 'u=1, i',
  'cookie': config.qaiuCookie,
  'Referer': `${config.qaiuBase}/`,
  'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.0.0 Safari/537.36 Edg/158.0.0.0',
});

function enc(url) { return encodeURIComponent(url); }

async function api(pathname) {
  const url = `${config.qaiuBase}${pathname}`;
  const res = await fetchTimeout(url, { headers: HEADERS() }, 45000);
  const text = await res.text();
  let json;
  try { json = JSON.parse(text); } catch { throw new Error(`qaiu 非 JSON 响应: ${text.slice(0, 120)}`); }
  if (!json.success && json.code !== 200) throw new Error(`qaiu 错误 ${json.code}: ${json.msg}`);
  return json;
}

/** 解析夸克分享 → { directLink, fileName, size, fileId, createTime, ... } */
export async function resolveQuark(shareUrl) {
  return withRetry(async () => {
    // 1. linkInfo（确认分享有效）
    await api(`/v2/linkInfo?url=${enc(shareUrl)}`);
    // 2. randomAuth（可选）
    try { await api('/v2/randomAuth?panType=QK'); } catch { /* 非必须 */ }
    // 3. parser（拿直链）
    const parsed = await api(`/json/parser?url=${enc(shareUrl)}`);
    const d = parsed.data || {};
    if (!d.directLink) throw new Error('qaiu parser 未返回 directLink');
    const f = d.fileInfo || {};
    return {
      shareUrl,
      directLink: d.directLink,
      fileName: f.fileName || '',
      size: Number(f.size) || 0,
      sizeStr: f.sizeStr || '',
      fileId: f.fileId || '',
      createTime: f.createTime || '',
      updateTime: f.updateTime || '',
      expires: d.expires || '',
      expiration: Number(d.expiration) || 0,
    };
  }, 3, 1500);
}

/** 解析 123 盘分享（保留旧通道兜底）——目前 qaiu 主要覆盖夸克，123 交给现有脚本 */
export async function resolveShare(url) {
  if (/pan\.quark\.cn\/s\//.test(url)) return resolveQuark(url);
  return null;
}

/** 直链下载到文件（支持断点续传 Range） */
export async function downloadDirect(directLink, dest, { onProgress } = {}) {
  let offset = 0;
  try { offset = fs.statSync(dest).size; } catch { offset = 0; }
  const headers = { 'User-Agent': 'Mozilla/5.0', ...(offset > 0 ? { Range: `bytes=${offset}-` } : {}) };
  const res = await fetchTimeout(directLink, { headers }, 120000);
  if (!res.ok && res.status !== 206) throw new Error(`下载失败 HTTP ${res.status}`);
  const total = Number(res.headers.get('content-length') || 0) + offset;
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  const fileStream = fs.createWriteStream(dest, { flags: offset > 0 ? 'a' : 'w' });
  let downloaded = offset;
  for await (const chunk of res.body) {
    downloaded += chunk.length;
    if (!fileStream.write(chunk)) await new Promise((r) => fileStream.once('drain', r));
    if (onProgress) onProgress(downloaded, total);
  }
  await new Promise((resolve, reject) => { fileStream.end(resolve); fileStream.on('error', reject); });
  return { size: downloaded, dest };
}
