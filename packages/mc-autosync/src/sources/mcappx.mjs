/**
 * mcappx.com 发现层：用 camoufox（过 CF Turnstile）抓最新版本页的夸克分享链接。
 * 返回 [{ url, target, version }] 喂给 quark 源下载。
 *
 * 复用 getmcappx.js 的 DOM 表达式（阶段 1/2/3），但用 playwright API 驱动 camoufox。
 */
import { config } from '../config.mjs';
import { launchChromium } from '../browser.mjs';

const START_URL = 'https://www.mcappx.com/#__tabbed_2_3';

// 阶段 1：首页版本页列表（大版本目录）
const INDEX_EXPR = `Array.from(document.querySelectorAll(
  "body > div.md-container > main > div > div.md-content > article > div:nth-child(9) > div.tabbed-content > div:nth-child(1) > div > div.tabbed-content > div:nth-child(3) > div a"
)).map(r => r.href)`;

// 阶段 2：版本页里的子版本页链接
const PAGE2_EXPR = 'Array.from(document.querySelectorAll("article p a")).map(r => r.href)';

// 阶段 3：子版本页上的网盘按钮（quark / 123pan）+ 架构 + 大小
const PAN_PAGE_EXPR = `(() => {
  const clean = (s) => (s || '').replace(/\\s+/g, ' ').trim();
  const archOf = (s) => { const m = /^(x64|x86|arm|arm64)$/i.exec(clean(s)); return m ? m[1].toLowerCase() : ''; };
  const hs = Array.from(document.querySelectorAll('h2, h3, h4'));
  const h = hs.find((x) => /文件下载/.test(x.textContent || ''));
  const set = h ? h.nextElementSibling : null;
  const archSet = set && set.matches('.tabbed-set') ? set : (set ? set.querySelector('.tabbed-set') : null);
  if (!archSet) return [];
  const labels = Array.from(archSet.querySelectorAll(':scope > .tabbed-labels > label')).map((l) => archOf(l.textContent));
  const blocks = Array.from(archSet.querySelectorAll(':scope > .tabbed-content > .tabbed-block'));
  const out = [];
  blocks.forEach((block, i) => {
    const a = Array.from(block.querySelectorAll('a')).find(
      (x) => /pan\\.quark\\.cn\\/s\\//.test(x.href) || /\\/123pan\\//.test(x.href));
    if (!a) return;
    out.push({ arch: labels[i] || '', url: a.href });
  });
  return out;
})()`;

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** 版本字符串排序（数字段比较），新的在前 */
function cmpVer(a, b) {
  const A = String(a).split('.').map(Number), B = String(b).split('.').map(Number);
  for (let i = 0; i < Math.max(A.length, B.length); i++) {
    const d = (B[i] || 0) - (A[i] || 0);
    if (d) return d;
  }
  return 0;
}

/**
 * 每次导航都用全新浏览器实例：实测在同一实例里连续 goto mcappx 多个页面会导致
 * "Target page, context or browser has been closed"（浏览器进程崩），单页面导航稳定。
 */
async function grabFresh(url, expr, timeout = 45000, settle = 600) {
  const browser = await launchChromium();
  try {
    const context = await browser.newContext({ locale: 'zh-CN' });
    const page = await context.newPage();
    try {
      await page.goto(url, { waitUntil: 'domcontentloaded', timeout });
      if (settle) await sleep(settle);
      const deadline = Date.now() + timeout;
      let last = [];
      while (Date.now() < deadline) {
        try {
          const v = await page.evaluate(expr);
          if (Array.isArray(v) && v.length) return v;
          if (Array.isArray(v)) last = v;
        } catch { /* 页面还在变 */ }
        await sleep(500);
      }
      return last;
    } finally {
      try { await context.close(); } catch { /* ignore */ }
    }
  } finally {
    try { await browser.close(); } catch { /* ignore */ }
  }
}

/**
 * 发现最新版本号的分享链接。
 * @param {number} maxVersions 检查最近几个子版本
 * @returns {Promise<Array<{url,target,version}>>}
 */
export async function discoverMcappx(maxVersions = 2) {
  const index = await grabFresh(START_URL, INDEX_EXPR, 60000, 1200);
  if (!index.length) throw new Error('mcappx 首页没抓到版本页列表（CF 可能没过）');
  const majors = index.slice(-2).reverse();

  const shares = [];
  for (const majorUrl of majors) {
    const subPages = await grabFresh(majorUrl, PAGE2_EXPR, 45000, 600);
    if (!subPages.length) continue;
    subPages.sort((a, b) => cmpVer(splitVersion(a), splitVersion(b)));
    for (const subUrl of subPages.slice(0, maxVersions)) {
      const panLinks = await grabFresh(subUrl, PAN_PAGE_EXPR, 45000, 600);
      for (const l of panLinks) {
        if (!/pan\.quark\.cn\/s\//.test(l.url)) continue;
        shares.push({ url: l.url, target: 'mcpc', version: splitVersion(subUrl), arch: l.arch });
      }
    }
  }
  return shares;
}

function splitVersion(url) {
  const segs = String(url).split('/').filter(Boolean);
  return decodeURIComponent(segs[segs.length - 1] || '');
}
