#!/usr/bin/env node
/**
 * mc-autosync 主入口。
 *   node dist/bundle.js           启动守护：web + 每天 0:0 定时同步
 *   node dist/bundle.js --once    立即跑一次全量同步后退出
 *   node dist/bundle.js --check   只检查更新（列出待更新，不上传）
 */
import fs from 'node:fs';
import { config, DL_DIR } from './config.mjs';
import { record, readStatus, writeStatus } from './records.mjs';
import { syncGithubSource } from './sources/github.mjs';
import { syncMcbeFromApi, syncMcpcFromApi } from './sources/mcapi.mjs';
import { syncBds } from './sources/bds.mjs';
import { syncJdk } from './sources/jdk.mjs';
import { syncNdk } from './sources/ndk.mjs';
import { startWeb, setTrigger } from './web.mjs';
import { closeBrowser, findChromium, launchChromium } from './browser.mjs';

const argv = process.argv.slice(2);
const ONCE = argv.includes('--once');
const PROBE = argv.includes('--probe');

/** 退出时清空下载缓存（state/downloads），避免反复同步把磁盘占满 */
let cacheCleaned = false;
function cleanupCache() {
  if (cacheCleaned) return;
  cacheCleaned = true;
  try { fs.rmSync(DL_DIR, { recursive: true, force: true }); } catch (e) {
    console.warn(`清理下载缓存失败：${e.message}`);
  }
}
process.on('exit', cleanupCache);
for (const sig of ['SIGINT', 'SIGTERM']) {
  process.on(sig, () => { cleanupCache(); process.exit(0); });
}


/** 超大源单次可选时间上限：0（默认）= 不限时一直跑；正数 = 到点收手、state 续跑 */
const TOOLS_MAX_MS = Math.max(0, Number(process.env.TOOLS_MAX_MINUTES || 0)) * 60 * 1000;

const SRC = {
  '7zip': () => syncGithubSource({
    id: '7zip',
    repo: 'ip7z/7zip',
    folder: 'Public/_cdnroot/execfile/7-zip',
    limit: 3,
  }),
  'nushell': () => syncGithubSource({
    id: 'nushell',
    repo: 'nushell/nushell',
    folder: 'Public/_cdnroot/execfile/nushell',
    limit: Infinity,
    concurrency: 4,
  }),
  'jdk': () => syncJdk(),
  'ndk': () => syncNdk(),
  'tools': async () => {
    // 三个超大源并行；每个源内部 4 并发，合计 12 并发。
    const [aria2, ffmpeg, llama] = await Promise.all([
      syncGithubSource({
        id: 'aria2', repo: 'aria2/aria2', folder: 'Public/_cdnroot/execfile/aria2',
        limit: Infinity, maxMs: TOOLS_MAX_MS, concurrency: 4,
      }),
      syncGithubSource({
        id: 'ffmpeg', repo: 'FFmpeg-Builds/FFmpeg-Builds', folder: 'Public/_cdnroot/execfile/ffmpeg',
        limit: Infinity, maxMs: TOOLS_MAX_MS, concurrency: 4,
      }),
      syncGithubSource({
        id: 'llamacpp', repo: 'ggml-org/llama.cpp', folder: 'Public/_cdnroot/execfile/llama.cpp',
        limit: 300, maxMs: TOOLS_MAX_MS, concurrency: 4,
      }),
    ]);
    return {
      id: 'tools',
      updates: [...(aria2.updates || []), ...(ffmpeg.updates || []), ...(llama.updates || [])],
      ms: Math.max(aria2.ms || 0, ffmpeg.ms || 0, llama.ms || 0),
      sub: [aria2.id, ffmpeg.id, llama.id],
    };
  },
  'launcher': async () => {
    const a = await syncGithubSource({
      id: 'fcl', repo: 'FCL-Team/FoldCraftLauncher', folder: 'mcbe/fcl', limit: 3, r2Section: 'fcl', link: 'mobile',
    });
    const b = await syncGithubSource({
      id: 'axolotl', repo: 'Axolotl-Launcher/Axolotl', folder: 'mcbe/axolotl', limit: 3, r2Section: 'axolotl', link: 'mobile',
    });
    return { id: 'launcher', updates: [...(a.updates || []), ...(b.updates || [])], ms: (a.ms || 0) + (b.ms || 0), sub: [a.id, b.id] };
  },
  'mcbe': () => syncMcbeFromApi(),
  'mcpc': () => syncMcpcFromApi(),
  'bds': () => syncBds(),
};

let running = false;
async function runOnce() {
  if (running) { console.log('已有同步在运行，跳过'); return; }
  running = true;
  const status = readStatus();
  status.running = true;
  writeStatus(status);
  const started = Date.now();
  console.log(`[${new Date().toISOString()}] 同步开始，源：${config.sources.join(',')}`);

  for (const src of config.sources) {
    const fn = SRC[src];
    if (!fn) { console.warn(`未知源 ${src}`); continue; }
    const t0 = Date.now();
    let result;
    try {
      result = await fn();
      const updates = result.updates || [];
      if (updates.length > 200) {
        const okN = updates.filter((u) => u.ok !== false).length;
        record({
          source: src,
          action: '批量同步',
          detail: `共 ${updates.length} 项（成功 ${okN}，失败 ${updates.length - okN}）`,
          ok: true,
          size: updates.reduce((s, u) => s + (Number(u.size) || 0), 0),
          ms: Date.now() - t0,
        });
      } else {
        for (const u of updates) {
          record({
            source: src,
            version: u.version || u.tag || '',
            action: u.retired ? '跳过(上游下架)' : (u.skipped ? '跳过(已存在)' : (u.ok === false ? '失败' : '上传+同步')),
            detail: u.error || u.name || u.url || '',
            ok: u.ok !== false,
            size: u.size || 0,
            ms: Date.now() - t0,
          });
        }
      }
      if (!updates.length) {
        record({ source: src, action: '检查完成', detail: '无更新', ok: true, ms: Date.now() - t0 });
      }
      console.log(`  [${src}] ${updates.length} 项更新，${((Date.now() - t0) / 1000).toFixed(1)}s`);
    } catch (e) {
      console.error(`  [${src}] 失败：${e.message}`);
      record({ source: src, action: '源失败', detail: e.message, ok: false, ms: Date.now() - t0 });
    }
  }

  await closeBrowser();
  status.running = false;
  status.lastRun = new Date().toISOString();
  status.runs = (status.runs || 0) + 1;
  status.lastMs = Date.now() - started;
  writeStatus(status);
  console.log(`同步完成，用时 ${((Date.now() - started) / 1000).toFixed(1)}s`);
  running = false;
}

/** 最近一个已到点的计划时间（今天 HH:MM 未到就取昨天） */
function latestSlot(now = new Date()) {
  const slot = new Date(now);
  slot.setHours(config.cronHour, config.cronMinute, 0, 0);
  if (slot.getTime() > now.getTime()) slot.setDate(slot.getDate() - 1);
  return slot;
}

/**
 * 每天 HH:MM 定时，带补跑：只要「上次运行 < 最近计划点」就立即跑一次。
 * 重启、Android 休眠、事件循环卡住错过整分钟，都能在下一次 tick 补上。
 */
function scheduleDaily() {
  const hh = String(config.cronHour).padStart(2, '0');
  const mm = String(config.cronMinute).padStart(2, '0');
  const tick = async () => {
    if (running) return;
    const status = readStatus();
    const slot = latestSlot(new Date());
    const last = status.lastRun ? new Date(status.lastRun) : null;
    if (!last || Number.isNaN(last.getTime()) || last.getTime() < slot.getTime()) {
      if (last) console.log(`补跑：上次 ${status.lastRun} < 计划 ${slot.toISOString()}`);
      await runOnce();
    }
  };
  setInterval(tick, 30 * 1000);
  tick();
  console.log(`定时任务已启动：每天 ${hh}:${mm}（错过会补跑）`);
}

async function main() {
  if (PROBE) {
    console.log(`chromium: ${findChromium() || '(未找到)'}`);
    try {
      const browser = await launchChromium();
      const v = browser.version ? browser.version() : '?';
      const ctx = await browser.newContext({ locale: 'zh-CN' });
      const page = await ctx.newPage();
      await page.goto('https://www.mcappx.com/', { waitUntil: 'domcontentloaded', timeout: 60000 });
      await new Promise((r) => setTimeout(r, 3000));
      const title = await page.title();
      console.log(`PROBE 打开成功：version=${v} title=${title} url=${page.url()}`);
      await browser.close();
      process.exit(0);
    } catch (e) {
      console.error('PROBE 失败：', e.stack || e.message);
      process.exit(1);
    }
  }
  setTrigger(runOnce);
  if (ONCE) {
    await runOnce();
    process.exit(0);
  }
  startWeb();
  if (!config.noSchedule) scheduleDaily();
  if (config.pendingSources?.length) {
    console.log(`待运行源（未启用，不在本次 sources）：${config.pendingSources.join(',')}`);
  }
  // 保活
  await new Promise(() => {});
}

main().catch((e) => {
  console.error('致命错误：', e.stack || e.message);
  process.exit(1);
});
