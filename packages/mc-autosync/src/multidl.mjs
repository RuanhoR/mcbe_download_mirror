/**
 * 多连接分段下载器：Range 切 N 段并发写同一文件，单连接慢时用。
 * 支持 refresh() 在鉴权失效（403/401）时换一条新直链（如重新请求 openlist 拿 302）。
 */
import fs from 'node:fs';
import path from 'node:path';
import { pool } from './util.mjs';
import { setProgress, clearProgress } from './progress.mjs';

function connectGate(ms = 30000) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(new Error('连接超时')), ms);
  return { signal: ctrl.signal, done: () => clearTimeout(timer) };
}

async function probe(url, headers) {
  const gate = connectGate(20000);
  let res;
  try {
    res = await fetch(url, { method: 'HEAD', headers, signal: gate.signal });
  } finally { gate.done(); }
  let total = Number(res.headers.get('content-length') || 0) || 0;
  let range = /bytes/i.test(res.headers.get('accept-ranges') || '');
  if (!total || !range) {
    const g2 = connectGate(20000);
    try {
      const r = await fetch(url, { headers: { ...headers, Range: 'bytes=0-0' }, signal: g2.signal });
      const cr = r.headers.get('content-range');
      if (cr && cr.includes('/')) total = Number(cr.split('/')[1]) || total;
      if (r.status === 206) range = true;
    } finally { g2.done(); }
  }
  return { total, range };
}

async function writeAt(handle, buf, position) {
  let off = 0;
  while (off < buf.length) {
    const { bytesWritten } = await handle.write(buf, off, buf.length - off, position + off);
    if (!bytesWritten) throw new Error('写入 0 字节');
    off += bytesWritten;
  }
}

/**
 * @param {string} url 直链
 * @param {string} dest 目标文件
 * @param {object} opts { connections, size, headers, refresh, label }
 */
export async function multiDownload(url, dest, opts = {}) {
  const {
    connections = 1, size = 0, headers = {}, refresh = null, label = '',
  } = opts;
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (fs.existsSync(dest) && (!size || fs.statSync(dest).size === size)) return fs.statSync(dest).size;

  let info = size ? { total: size, range: true } : await probe(url, headers);
  const total = info.total;
  let conns = Math.max(1, connections);
  if (!info.range || !total || total < 4 * 1024 * 1024) conns = 1;

  let handle = null;
  let done = 0;
  let lastReport = 0;
  let started = Date.now();
  const report = (force = false) => {
    const now = Date.now();
    if (!force && now - lastReport < 1000) return;
    lastReport = now;
    const sec = Math.max(0.001, (now - started) / 1000);
    setProgress(label || dest, {
      source: opts.source || '', name: label || dest,
      done, total, connections: conns, speed: Math.round(done / sec),
    });
  };

  try {
    if (conns === 1) {
      const offset = 0;
      handle = await fs.promises.open(dest, 'w');
      let u = url;
      for (let attempt = 1; attempt <= 3; attempt++) {
        try {
          const gate = connectGate(30000);
          let res;
          try { res = await fetch(u, { headers, signal: gate.signal }); } finally { gate.done(); }
          if (!res.ok) throw new Error(`下载 HTTP ${res.status}`);
          report(true);
          for await (const chunk of res.body) {
            await writeAt(handle, Buffer.from(chunk), done);
            done += chunk.length;
            report();
          }
          break;
        } catch (e) {
          if (attempt === 3) throw e;
          if (/429/i.test(String(e.message))) {
            await new Promise((r) => setTimeout(r, 2500 * attempt + Math.random() * 1000));
          } else {
            if (refresh) u = await refresh();
            await new Promise((r) => setTimeout(r, 1000 * attempt));
          }
        }
      }
    } else {
      handle = await fs.promises.open(dest, 'w+');
      await handle.truncate(total);
      const chunkSize = Math.ceil(total / conns);
      const chunks = [];
      for (let i = 0; i < conns; i++) {
        const start = i * chunkSize;
        const end = Math.min(total - 1, start + chunkSize - 1);
        if (start <= end) chunks.push({ i, start, end });
      }
      await pool(chunks, conns, async (c) => {
        await new Promise((r) => setTimeout(r, c.i * 80));
        let u = url;
        for (let attempt = 1; attempt <= 3; attempt++) {
          try {
            const gate = connectGate(30000);
            let res;
            try {
              res = await fetch(u, { headers: { ...headers, Range: `bytes=${c.start}-${c.end}` }, signal: gate.signal });
            } finally { gate.done(); }
            if (res.status !== 206) throw new Error(`Range 失败 HTTP ${res.status}`);
            let pos = c.start;
            for await (const chunk of res.body) {
              await writeAt(handle, Buffer.from(chunk), pos);
              pos += chunk.length;
              done += chunk.length;
              report();
            }
            if (pos - 1 < c.end && pos <= total) {
              // 服务端提前结束：补齐剩余（极少见）
              while (pos <= c.end) {
                const g = connectGate(30000);
                let r2;
                try { r2 = await fetch(u, { headers: { ...headers, Range: `bytes=${pos}-${c.end}` }, signal: g.signal }); } finally { g.done(); }
                if (r2.status !== 206) throw new Error(`补 Range 失败 HTTP ${r2.status}`);
                for await (const chunk of r2.body) {
                  await writeAt(handle, Buffer.from(chunk), pos);
                  pos += chunk.length;
                  done += chunk.length;
                  report();
                }
              }
            }
            return;
          } catch (e) {
            if (attempt === 3) throw e;
            if (/429/i.test(String(e.message))) {
              await new Promise((r) => setTimeout(r, 2500 * attempt + Math.random() * 1000));
            } else {
              if (refresh) { try { u = await refresh(); } catch { /* ignore */ } }
              await new Promise((r) => setTimeout(r, 1000 * attempt));
            }
          }
        }
      });
    }
    await handle.close();
    handle = null;
    const actual = fs.statSync(dest).size;
    if (total && actual !== total) throw new Error(`下载不完整 ${actual}/${total}`);
    report(true);
    return actual;
  } finally {
    if (handle) { try { await handle.close(); } catch { /* ignore */ } }
    clearProgress(label || dest);
  }
}
