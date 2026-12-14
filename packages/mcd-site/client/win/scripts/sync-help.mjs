#!/usr/bin/env node
/**
 * 把 https://www.mcappx.com/help/ 抓成客户端可离线使用的知识库 resources/help.json。
 *
 * 抓取方式刻意与 packages/cf-worker-api/scripts/publish/getmcappx.js 保持同构：
 * 站点挂在 Turnstile 后面，直接 fetch 拿不到正文，所以启动真实 Edge（CDP），
 * 页面在浏览器里自己过盾，再用 Runtime.evaluate 从渲染后的 DOM 取文本。
 * 这里不做版本发现、不写远端、不依赖 cookie，只有一个页面，抓完即走：
 *
 *   node scripts/sync-help.mjs                 # headless，写 resources/help.json + help.txt
 *   node scripts/sync-help.mjs --headed       # 显示 Edge 窗口（过盾失败时人工看一眼）
 *   node scripts/sync-help.mjs --port=9348    # 换 CDP 端口
 *   node scripts/sync-help.mjs --dry-run      # 只打印统计，不落盘
 *
 * 帮助页的安装/问答大量藏在 <details> / tabbed 块里，innerText 会把隐藏内容
 * 整个丢掉，所以取文本时先把 details 全部展开，再按「块元素」遍历 textContent，
 * 而不是读 article.innerText。
 *
 * 结构化后的知识分两层：
 *   - 抓取层：sections / blocks / links / errorCodes / rawText（每次刷新）
 *   - 人工层：resources/help.overlay.json 里的 solutions / installGuides / checks
 *     （按抓取内容整理的可执行修复建议，抓站失败也不会丢）
 * 两层合并成最终 help.json，客户端只读这一个文件。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn, spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

const WIN_DIR = path.join(__dirname, '..');
const RES_DIR = path.join(WIN_DIR, 'resources');
const CACHE_DIR = path.join(WIN_DIR, '.cache');
const PROFILE_DIR = path.join(CACHE_DIR, 'edge-help');
const OUT_JSON = path.join(RES_DIR, 'help.json');
const OUT_TXT = path.join(RES_DIR, 'help.txt');
const OVERLAY = path.join(RES_DIR, 'help.overlay.json');

const argv = process.argv.slice(2);
const hasFlag = (...n) => n.some((x) => argv.includes(x));
const flagValue = (...names) => {
	for (const n of names) {
		const hit = argv.find((a) => a.startsWith(`${n}=`));
		if (hit) return hit.slice(n.length + 1);
	}
	return undefined;
};
const HEADED = hasFlag('--headed');
const DRY_RUN = hasFlag('--dry-run');
const PORT = Number(process.env.CDP_PORT || flagValue('--port') || 9347);
const URL = process.env.HELP_URL || flagValue('--url') || 'https://www.mcappx.com/help/';
/**
 * 帮助中心主页的「游戏安装」是折叠块，真正的安装教程在子页；GDK 静默安装的
 * 命令行参数只在开发者文档里。四页一起抓，客户端才拿得到完整依据。
 */
const PAGES = [
	{ key: 'help', url: 'https://www.mcappx.com/help/', marker: '我们未能解决的问题', minText: 20000 },
	{ key: 'gdk-install', url: 'https://www.mcappx.com/help/gdk-install/', marker: '安装游戏', minText: 2000 },
	{ key: 'uwp-install', url: 'https://www.mcappx.com/help/uwp-install/', marker: '安装游戏', minText: 2000 },
	{ key: 'gdk-installer', url: 'https://www.mcappx.com/dev-docs/gdk-installer/', marker: '/NORESTART', minText: 2000 },
];
const TIMEOUT = Number(process.env.HELP_TIMEOUT || flagValue('--timeout') || 60000);

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function findEdge() {
	const candidates = [
		process.env.EDGE_PATH || '',
		'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
		'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
		path.join(process.env.LOCALAPPDATA || '', 'Microsoft/Edge/Application/msedge.exe'),
	].filter(Boolean);
	for (const c of candidates) if (fs.existsSync(c)) return c;
	throw new Error('找不到 msedge.exe，可用 EDGE_PATH 指定');
}

function launchEdge() {
	fs.mkdirSync(PROFILE_DIR, { recursive: true });
	const args = [
		`--remote-debugging-port=${PORT}`,
		`--user-data-dir=${PROFILE_DIR}`,
		'--remote-allow-origins=*',
		'--no-first-run',
		'--no-default-browser-check',
		'--disable-blink-features=AutomationControlled',
		'about:blank',
	];
	if (!HEADED) args.unshift('--headless=new');
	const proc = spawn(findEdge(), args, { stdio: 'ignore' });
	proc.on('error', () => {});
	return proc;
}

async function waitForDevtools(timeout = 20000) {
	const deadline = Date.now() + timeout;
	while (Date.now() < deadline) {
		try {
			const res = await fetch(`http://127.0.0.1:${PORT}/json/version`);
			if (res.ok) return (await res.json()).webSocketDebuggerUrl;
		} catch { /* 还没起来 */ }
		await sleep(200);
	}
	throw new Error('Edge DevTools 端口未就绪');
}

/** 只实现用得到的两个 CDP 方法：导航 + 求值。和 getmcappx.js 的 CDP 类是同一套。 */
class CDP {
	constructor(wsUrl) {
		this.url = wsUrl;
		this.nextId = 1;
		this.pending = new Map();
	}
	async open() {
		this.ws = new WebSocket(this.url);
		await new Promise((resolve, reject) => {
			const onError = () => reject(new Error(`WebSocket 连接失败: ${this.url}`));
			this.ws.addEventListener('open', () => { this.ws.removeEventListener('error', onError); resolve(); }, { once: true });
			this.ws.addEventListener('error', onError, { once: true });
		});
		this.ws.addEventListener('message', (ev) => {
			let msg; try { msg = JSON.parse(String(ev.data)); } catch { return; }
			if (msg.id == null) return;
			const entry = this.pending.get(msg.id);
			if (!entry) return;
			this.pending.delete(msg.id);
			if (msg.error) entry.reject(new Error(msg.error.message || 'CDP error'));
			else entry.resolve(msg.result || {});
		});
	}
	send(method, params = {}, sessionId) {
		const id = this.nextId++;
		const payload = { id, method, params };
		if (sessionId) payload.sessionId = sessionId;
		return new Promise((resolve, reject) => {
			this.pending.set(id, { resolve, reject });
			this.ws.send(JSON.stringify(payload));
			setTimeout(() => {
				if (this.pending.has(id)) { this.pending.delete(id); reject(new Error(`CDP 超时: ${method}`)); }
			}, TIMEOUT + 15000);
		});
	}
	close() { try { this.ws.close(); } catch { /* ignore */ } }
}

/**
 * 页面内执行的取文本脚本。
 *
 * 1. 展开所有 <details>（帮助页的「点击展开帮助」），并去掉会隐藏文本的
 *    hidden 属性；tabbed 块的其它标签同样保留，客户端要的是全文。
 * 2. 按 DOM 顺序收集块级元素的 textContent，跳过被父块包含的行内元素，
 *    避免同一句话重复出现。
 * 3. 顺手把标题层级、链接、图片地址带出来。
 */
const EXTRACT_EXPR = `(() => {
  document.querySelectorAll('details').forEach(d => { d.open = true; });
  document.querySelectorAll('[hidden]').forEach(e => e.removeAttribute('hidden'));
  const article = document.querySelector('article') || document.body;
  const blockTags = new Set(['H1','H2','H3','H4','H5','H6','P','LI','PRE','BLOCKQUOTE','SUMMARY','TD','TH','FIGCAPTION','DT','DD']);
  const blocks = [];
  const walker = document.createTreeWalker(article, NodeFilter.SHOW_ELEMENT);
  let node = walker.currentNode;
  while (node) {
    if (blockTags.has(node.tagName)) {
      const text = (node.textContent || '').replace(/\\s+/g, ' ').trim();
      if (text) blocks.push({ tag: node.tagName.toLowerCase(), level: /^H[1-6]$/.test(node.tagName) ? Number(node.tagName[1]) : 0, text });
    }
    node = walker.nextNode();
  }
  const links = Array.from(article.querySelectorAll('a[href]')).map(a => ({
    text: (a.textContent || '').replace(/\\s+/g, ' ').trim(),
    href: a.href,
  })).filter(x => x.text || x.href);
  const images = Array.from(article.querySelectorAll('img[src]')).map(i => i.src);
  return {
    title: document.title,
    url: location.href,
    blocks,
    links,
    images,
    rawText: blocks.map(b => b.text).join('\\n'),
  };
})()`;

function buildSections(page) {
	const sections = [];
	let current = { level: 0, title: '概述', lines: [] };
	for (const b of page.blocks) {
		if (b.level >= 2) {
			if (current.lines.length || current.title !== '概述') sections.push({ ...current, text: current.lines.join('\n') });
			current = { level: b.level, title: b.text, lines: [] };
		} else {
			current.lines.push(b.text);
		}
	}
	if (current.lines.length) sections.push({ ...current, text: current.lines.join('\n') });
	return sections;
}

function loadOverlay() {
	if (!fs.existsSync(OVERLAY)) return {};
	try { return JSON.parse(fs.readFileSync(OVERLAY, 'utf8')); }
	catch (err) { console.warn(`help.overlay.json 解析失败（${err.message}），只写抓取层`); return {}; }
}

/** 打开一个页面，等正文里出现「末尾标记」后再取全文；拿不到就带诊断信息报错。 */
async function scrapePage(cdp, sessionId, spec) {
	await cdp.send('Page.navigate', { url: spec.url }, sessionId);
	// 导航返回只代表「已发出」，先给页面一段沉降时间再开始轮询
	await sleep(1500);
	let last = null;
	const deadline = Date.now() + TIMEOUT;
	while (Date.now() < deadline) {
		try {
			const res = await cdp.send('Runtime.evaluate', { expression: EXTRACT_EXPR, returnByValue: true, awaitPromise: true }, sessionId);
			const value = res.result && res.result.value;
			if (value && value.rawText) {
				last = value;
				if (value.rawText.length >= spec.minText && value.rawText.includes(spec.marker)) return value;
			}
		} catch { /* DOM 还没就绪 */ }
		await sleep(600);
	}
	throw new Error(
		`${spec.url} 正文未就绪（最后拿到 ${last ? last.rawText.length : 0} 字，需要 >= ${spec.minText} 且包含「${spec.marker}」；` +
			'可能被 Turnstile 拦住，试试 --headed 或调大 --timeout）',
	);
}

async function main() {
	let edge = null;
	let cdp = null;
	const cleanup = () => {
		if (cdp) cdp.close();
		if (edge) { try { spawnSync('taskkill', ['/PID', String(edge.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* ignore */ } }
	};
	process.on('exit', cleanup);
	try {
		const specs = PAGES.map((p) => (p.key === 'help' && URL !== p.url ? { ...p, url: URL } : p));
		console.log(`启动 Edge（headless=${!HEADED}），抓取 ${specs.length} 个页面`);
		edge = launchEdge();
		const wsUrl = await waitForDevtools();
		cdp = new CDP(wsUrl);
		await cdp.open();
		const { targetId } = await cdp.send('Target.createTarget', { url: 'about:blank' });
		const { sessionId } = await cdp.send('Target.attachToTarget', { targetId, flatten: true });
		await cdp.send('Page.enable', {}, sessionId);
		await cdp.send('Runtime.enable', {}, sessionId);

		const pages = [];
		for (const spec of specs) {
			console.log(`  → ${spec.url}`);
			const page = await scrapePage(cdp, sessionId, spec);
			const sections = buildSections(page);
			pages.push({
				key: spec.key,
				url: spec.url,
				title: page.title,
				charCount: page.rawText.length,
				sections,
				links: page.links,
				rawText: page.rawText,
			});
			console.log(`    ${page.rawText.length} 字 / ${sections.length} 段 / ${page.links.length} 链接`);
		}

		const overlay = loadOverlay();
		const rawText = pages.map((p) => `\n===== ${p.title} (${p.url}) =====\n${p.rawText}`).join('\n');
		const links = pages.flatMap((p) => p.links);
		const codes = Array.from(new Set((rawText.match(/0x[0-9a-fA-F]{6,8}/g) || []).map((s) => s.toUpperCase()))).sort();
		const payload = {
			source: specs.map((s) => s.url),
			scrapedAt: new Date().toISOString(),
			title: pages[0].title,
			pages,
			sections: pages.flatMap((p) => p.sections.map((s) => ({ ...s, page: p.key }))),
			links,
			images: Array.from(new Set(pages.flatMap((p) => p.links.filter((l) => /\.(png|jpg)$/i.test(l.href)).map((l) => l.href)))),
			errorCodes: codes,
			rawText,
			solutions: overlay.solutions || [],
			installGuides: overlay.installGuides || {},
			checks: overlay.checks || [],
		};
		console.log(`合计 ${rawText.length} 字，章节 ${payload.sections.length} 段，链接 ${links.length} 条，错误码 ${codes.length} 个`);
		console.log(`人工层：${payload.solutions.length} 条修复方案 / ${Object.keys(payload.installGuides).length} 份安装指引 / ${payload.checks.length} 项自检`);
		if (DRY_RUN) { console.log('DRY_RUN：不写文件'); return; }
		fs.mkdirSync(RES_DIR, { recursive: true });
		fs.writeFileSync(OUT_JSON, JSON.stringify(payload, null, 2), 'utf8');
		fs.writeFileSync(OUT_TXT, `# MCAPPX 帮助中心全文快照\n# ${payload.scrapedAt}\n# ${specs.map((s) => s.url).join(' | ')}\n${rawText}\n`, 'utf8');
		console.log(`已写入 ${path.relative(WIN_DIR, OUT_JSON)} 与 ${path.relative(WIN_DIR, OUT_TXT)}`);
	} finally {
		cleanup();
	}
}

main().catch((err) => { console.error('抓取失败：', err && err.stack ? err.stack : err); process.exitCode = 1; });
