/**
 * 运行记录：一条条追加到 records.jsonl，web 界面读它展示最近使用记录。
 * 每条 = 一次同步任务的执行结果（来源、版本、动作、成功/失败、耗时）。
 */
import fs from 'node:fs';
import path from 'node:path';
import { DATA_DIR } from './config.mjs';
import { appendLine, readJson, writeJson } from './util.mjs';

const FILE = path.join(DATA_DIR, 'records.jsonl');

export function record(entry) {
  const row = {
    id: `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
    at: new Date().toISOString(),
    source: entry.source || '',
    version: entry.version || '',
    action: entry.action || '',
    detail: entry.detail || '',
    ok: entry.ok !== false,
    ms: entry.ms || 0,
    size: entry.size || 0,
  };
  appendLine(FILE, JSON.stringify(row));
  return row;
}

export function readRecords(limit = 100) {
  try {
    const text = fs.readFileSync(FILE, 'utf8');
    const rows = text.split('\n').filter(Boolean).map((l) => {
      try { return JSON.parse(l); } catch { return null; }
    }).filter(Boolean);
    return rows.reverse().slice(0, limit);
  } catch {
    return [];
  }
}

export function readStatus() {
  return readJson(path.join(DATA_DIR, 'state.json'), { lastRun: null, running: false, runs: 0 });
}
export function writeStatus(s) {
  writeJson(path.join(DATA_DIR, 'state.json'), s);
}
