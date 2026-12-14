/**
 * Web 界面：展示最近使用记录 + 同步状态 + 手动触发同步。
 * 零依赖，Node 原生 http。
 */
import http from 'node:http';
import { config } from './config.mjs';
import { readRecords, readStatus } from './records.mjs';
import { readProgress } from './progress.mjs';
import { ts, fmtSize } from './util.mjs';

let triggerFn = null;
export function setTrigger(fn) { triggerFn = fn; }

function html(records, status, progress) {
  const active = progress?.active || [];
  const running = active.map((p) => {
    const pct = p.total ? Math.min(100, (p.done / p.total) * 100) : 0;
    return `<div style="margin:8px 0">
      <div class="stat"><b>${esc(p.source || '同步')}</b> · ${esc(p.name || '')} · ${pct.toFixed(1)}% · ${fmtSize(p.done)}/${fmtSize(p.total)} · ${p.connections || 1} 连接 · ${p.speed ? fmtSize(p.speed) + '/s' : ''}</div>
      <div style="height:6px;background:#eef0f2;border-radius:4px;overflow:hidden"><div style="height:100%;width:${pct.toFixed(1)}%;background:#2563eb"></div></div>
    </div>`;
  }).join('');
  const rows = records.map((r) => `
    <tr>
      <td class="t">${ts(r.at)}</td>
      <td><span class="badge ${r.source}">${esc(r.source)}</span></td>
      <td>${esc(r.version || '-')}</td>
      <td>${esc(r.action || '-')}</td>
      <td>${esc(r.detail || '')}</td>
      <td class="r">${r.size ? fmtSize(r.size) : '-'}</td>
      <td class="r">${r.ms ? (r.ms / 1000).toFixed(1) + 's' : '-'}</td>
      <td class="${r.ok ? 'ok' : 'fail'}">${r.ok ? '成功' : '失败'}</td>
    </tr>`).join('');
  return `<!doctype html><html lang="zh-CN"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>mc-autosync 记录</title>
<style>
:root{color-scheme:light;font-family:system-ui,-apple-system,"Segoe UI",sans-serif;background:#f5f6f8;color:#1a1d21}
*{box-sizing:border-box}body{margin:0;padding:24px;max-width:1200px;margin:0 auto}
h1{font-size:20px;margin:0 0 4px}.sub{color:#666;font-size:13px;margin-bottom:20px}
.card{background:#fff;border:1px solid #e3e6ea;border-radius:10px;padding:16px;margin-bottom:16px}
.bar{display:flex;gap:12px;align-items:center;flex-wrap:wrap}
button{background:#2563eb;color:#fff;border:0;border-radius:6px;padding:8px 16px;cursor:pointer;font-size:13px}
button:disabled{opacity:.5;cursor:wait}.stat{font-size:13px;color:#444}
table{width:100%;border-collapse:collapse;font-size:12px;background:#fff}
th,td{padding:8px 10px;text-align:left;border-bottom:1px solid #eef0f2;white-space:nowrap;max-width:280px;overflow:hidden;text-overflow:ellipsis}
th{background:#fafbfc;color:#555;font-weight:600}.t{color:#888}.r{text-align:right}
.ok{color:#16a34a;font-weight:600}.fail{color:#dc2626;font-weight:600}
.badge{padding:2px 8px;border-radius:10px;background:#eef2ff;color:#4338ca;font-size:11px}
.badge.mcbe,.badge.mcpc{background:#fef3c7;color:#92400e}
.badge.launcher{background:#dcfce7;color:#166534}
.empty{padding:32px;text-align:center;color:#999}
</style></head><body>
<h1>mc-autosync</h1>
<div class="sub">定时更新 · 139 云盘上传 · R2 同步 · 最近使用记录</div>
<div class="card"><div class="bar">
  <button id="sync" onclick="runSync()">立即同步</button>
  <span class="stat" id="stat">上次运行：${status.lastRun ? ts(status.lastRun) : '从未'} · 累计 ${status.runs || 0} 次${status.running ? ' · <b style="color:#2563eb">正在同步</b>' : ''}</span>
  <span class="stat">定时：每天 ${String(config.cronHour).padStart(2, '0')}:${String(config.cronMinute).padStart(2, '0')}</span>
</div></div>
<div class="card">
  <div class="stat" style="font-weight:600;margin-bottom:6px">正在运行${active.length ? `（${active.length}）` : ''}</div>
  ${running || '<div class="stat" style="color:#999">空闲</div>'}
</div>
<div class="card" style="padding:0;overflow-x:auto">
${rows ? `<table><thead><tr><th>时间</th><th>来源</th><th>版本</th><th>动作</th><th>详情</th><th>大小</th><th>耗时</th><th>结果</th></tr></thead><tbody>${rows}</tbody></table>` : '<div class="empty">暂无记录，点「立即同步」开始</div>'}
</div>
<script>
async function runSync(){const b=document.getElementById('sync');b.disabled=true;b.textContent='同步中…';
try{await fetch('/api/sync',{method:'POST'});alert('已触发同步，请稍后刷新');}
catch(e){alert('触发失败: '+e.message)}finally{b.disabled=false;b.textContent='立即同步'}}
setTimeout(()=>location.reload(), ${active.length ? 3000 : 7000});
</script></body></html>`;
}
function esc(s) { return String(s ?? '').replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }

export function startWeb() {
  const server = http.createServer(async (req, res) => {
    try {
      if (req.url === '/' || req.url.startsWith('/?')) {
        const recs = readRecords(200);
        const status = readStatus();
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
        res.end(html(recs, status, readProgress()));
      } else if (req.url === '/api/records') {
        res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
        res.end(JSON.stringify({ records: readRecords(200), status: readStatus(), progress: readProgress() }));
      } else if (req.url === '/api/sync' && req.method === 'POST') {
        if (!triggerFn) { res.writeHead(503); res.end('sync unavailable'); return; }
        // 异步触发，不阻塞响应
        triggerFn().catch(() => {});
        res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
        res.end(JSON.stringify({ ok: true, started: true }));
      } else {
        res.writeHead(404); res.end('not found');
      }
    } catch (e) {
      res.writeHead(500); res.end(String(e.message || e));
    }
  });
  server.listen(config.port, config.host, () => {
    console.log(`Web 界面：http://${config.host}:${config.port}`);
  });
  return server;
}
