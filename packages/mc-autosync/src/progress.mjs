/**
 * 正在运行的下载进度：各下载器把当前文件写进来，定期落盘给 Web 界面展示。
 */
import fs from 'node:fs';
import path from 'node:path';
import { DATA_DIR } from './config.mjs';

const FILE = path.join(DATA_DIR, 'progress.json');
const active = new Map();
let timer = null;

function flush() {
  try {
    fs.mkdirSync(DATA_DIR, { recursive: true });
    fs.writeFileSync(FILE, JSON.stringify({
      at: new Date().toISOString(),
      active: [...active.values()],
    }));
  } catch { /* ignore */ }
}

export function setProgress(id, info) {
  active.set(id, { id, ...info, at: new Date().toISOString() });
  if (!timer) timer = setInterval(flush, 1000);
}

export function clearProgress(id) {
  active.delete(id);
  if (!active.size && timer) { clearInterval(timer); timer = null; }
  flush();
}

export function readProgress() {
  try {
    const p = JSON.parse(fs.readFileSync(FILE, 'utf8'));
    // SIGKILL 不会触发清理，超过 10 分钟的条目视为过期，避免网页显示幽灵任务
    p.active = (p.active || []).filter((x) => Date.now() - new Date(x.at).getTime() < 10 * 60 * 1000);
    return p;
  } catch { return { at: null, active: [] }; }
}

process.on('exit', flush);
