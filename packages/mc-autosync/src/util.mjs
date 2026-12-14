/** 通用工具 */
import fs from 'node:fs';
import path from 'node:path';

export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** 带超时的 fetch（undici/fetch 原生 signal） */
export async function fetchTimeout(url, opts = {}, ms = 30000) {
  const ctrl = new AbortController();
  const t = setTimeout(() => ctrl.abort(), ms);
  try {
    return await fetch(url, { ...opts, signal: ctrl.signal });
  } finally {
    clearTimeout(t);
  }
}

/** 并发池 */
export async function pool(items, size, worker) {
  const queue = items.slice();
  const runners = [];
  for (let i = 0; i < Math.min(size, queue.length); i++) {
    runners.push((async () => {
      for (;;) {
        const item = queue.shift();
        if (item === undefined) return;
        await worker(item);
      }
    })());
  }
  await Promise.all(runners);
}

export async function withRetry(fn, times = 3, delay = 800) {
  let last;
  for (let i = 0; i < times; i++) {
    try { return await fn(); } catch (e) {
      last = e;
      if (i < times - 1) await sleep(delay * (i + 1));
    }
  }
  throw last;
}

/** JSON 文件读写（原子写） */
export function readJson(p, fallback) {
  try { return JSON.parse(fs.readFileSync(p, 'utf8')); } catch { return fallback; }
}
export function writeJson(p, data) {
  fs.mkdirSync(path.dirname(p), { recursive: true });
  const tmp = `${p}.tmp-${process.pid}`;
  fs.writeFileSync(tmp, JSON.stringify(data, null, 2), 'utf8');
  fs.renameSync(tmp, p);
}

/** 追加一行到日志 */
export function appendLine(p, text) {
  fs.mkdirSync(path.dirname(p), { recursive: true });
  fs.appendFileSync(p, `${text}\n`, 'utf8');
}

export function fmtSize(n) {
  n = Number(n) || 0;
  if (n < 1024) return `${n}B`;
  if (n < 1048576) return `${(n / 1024).toFixed(1)}KB`;
  if (n < 1073741824) return `${(n / 1048576).toFixed(1)}M`;
  return `${(n / 1073741824).toFixed(2)}G`;
}

export function parseSize(str) {
  const m = /^([\d.]+)\s*(B|K|KB|M|MB|G|GB)?$/i.exec(String(str || '').trim());
  if (!m) return 0;
  const factor = { B: 1, K: 1024, KB: 1024, M: 1048576, MB: 1048576, G: 1073741824, GB: 1073741824 }[(m[2] || 'B').toUpperCase()];
  return Math.round(Number(m[1]) * (factor || 1));
}

/** 人类可读时间 */
export function ts(iso) {
  const d = iso ? new Date(iso) : new Date();
  return d.toLocaleString('zh-CN', { hour12: false });
}
