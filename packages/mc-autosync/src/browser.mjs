/**
 * 内置过 CF 浏览器：camoufox（反指纹 Firefox，免 key，Linux x64）。
 *
 * 两种驱动方式：
 *   1) camoufox API（playwright 兼容）—— 默认，过 Turnstile 能力强
 *   2) 原生 CDP —— 复用项目现有 getmcappx.js 的 CDP 类，适合已有 profile 复用
 *
 * 这里统一走 camoufox.launch → 浏览器进程，再用 CDP 连接做页面抓取，
 * 这样既能过 CF，又能复用成熟的 Tab.grab(expr) 轮询逻辑。
 *
 * 二进制由 `npm run fetch:browser` 预置到 dist/native/camoufox/；
 * 运行时用 CAMOUFOX_BINARY_PATH 指向它（prepare/bundle 已内联默认值）。
 */
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { spawn } from 'node:child_process';
import { config, NATIVE_DIR } from './config.mjs';
import { sleep, fetchTimeout } from './util.mjs';

/** 找 camoufox 可执行文件（构建产物内联路径 > env > dist/native 扫描） */
export function findBinary() {
  if (config.browserPath && fs.existsSync(config.browserPath)) return config.browserPath;
  if (process.env.CAMOUFOX_BINARY_PATH && fs.existsSync(process.env.CAMOUFOX_BINARY_PATH)) {
    return process.env.CAMOUFOX_BINARY_PATH;
  }
  // dist/native/camoufox 下找可执行
  const roots = [NATIVE_DIR, path.join(NATIVE_DIR, 'camoufox'), path.join(NATIVE_DIR, 'browsers')];
  for (const root of roots) {
    if (!fs.existsSync(root)) continue;
    const stack = [root];
    while (stack.length) {
      const dir = stack.pop();
      let entries = [];
      try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { continue; }
      for (const e of entries) {
        const full = path.join(dir, e.name);
        if (e.isDirectory()) { stack.push(full); continue; }
        if (/^(camoufox|firefox)$/i.test(e.name) || /^camoufox-bin$/i.test(e.name)) {
          if (process.platform !== 'win32' || /\.exe$/i.test(e.name)) return full;
        }
      }
    }
  }
  return '';
}

/** 用 camoufox API 启动浏览器，返回 playwright Browser 对象 */
export async function launchCamoufox() {
  let mod;
  // 优先从 dist/native/node_modules 加载（部署时随 dist 一起发布），
  // 其次从常规 node_modules 加载（源码直跑/开发）。
  const camouEntry = path.join(NATIVE_DIR, 'node_modules', 'camoufox', 'dist', 'index.js');
  const candidates = [
    pathToFileURL(camouEntry).href,
    'camoufox',
  ];
  let lastErr;
  for (const c of candidates) {
    try { mod = await import(c); break; } catch (e) { lastErr = e; }
  }
  if (!mod) {
    const msg = lastErr && lastErr.message ? lastErr.message : String(lastErr);
    throw new Error('camoufox 未安装：' + msg + '（先 pnpm fetch:deps）');
  }
  const Camoufox = mod.Camoufox || mod.default?.Camoufox || mod.default;
  const binary = findBinary();
  const opts = {
    headless: config.headed !== true,
    os: config.browserOs || 'windows',
    geoip: false,
    humanize: true,
    blockImages: false,
  };
  if (binary) opts.executablePath = binary;
  const browser = await Camoufox(opts);
  return browser;
}

/** 极简 CDP 客户端（原生 WebSocket，无依赖） */
export class CDP {
  constructor(url) {
    this.url = url;
    this.nextId = 1;
    this.pending = new Map();
    this.closed = false;
  }
  async open() {
    this.ws = new WebSocket(this.url);
    await new Promise((resolve, reject) => {
      const onErr = () => reject(new Error(`WebSocket 连接失败: ${this.url}`));
      this.ws.addEventListener('open', () => { this.ws.removeEventListener('error', onErr); resolve(); }, { once: true });
      this.ws.addEventListener('error', onErr, { once: true });
    });
    this.ws.addEventListener('message', (ev) => this._onMessage(String(ev.data)));
    this.ws.addEventListener('close', () => {
      this.closed = true;
      for (const { reject } of this.pending.values()) reject(new Error('DevTools 连接已关闭'));
      this.pending.clear();
    });
  }
  _onMessage(raw) {
    let msg;
    try { msg = JSON.parse(raw); } catch { return; }
    if (msg.id != null && this.pending.has(msg.id)) {
      const { resolve, reject } = this.pending.get(msg.id);
      this.pending.delete(msg.id);
      msg.error ? reject(new Error(msg.error.message)) : resolve(msg.result || {});
    }
  }
  send(method, params = {}, sessionId) {
    if (this.closed) return Promise.reject(new Error('DevTools 连接已关闭'));
    const id = this.nextId++;
    const payload = { id, method, params };
    if (sessionId) payload.sessionId = sessionId;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify(payload));
      setTimeout(() => {
        if (this.pending.has(id)) { this.pending.delete(id); reject(new Error(`CDP 超时: ${method}`)); }
      }, 90000);
    });
  }
  close() { this.closed = true; try { this.ws.close(); } catch { /* ignore */ } }
}

/** Tab：导航 + 轮询取 DOM 表达式结果 */
export class Tab {
  constructor(cdp, sessionId, targetId) {
    this.cdp = cdp; this.sessionId = sessionId; this.targetId = targetId;
  }
  static async create(cdp) {
    const { targetId } = await cdp.send('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await cdp.send('Target.attachToTarget', { targetId, flatten: true });
    await cdp.send('Page.enable', {}, sessionId);
    await cdp.send('Runtime.enable', {}, sessionId);
    return new Tab(cdp, sessionId, targetId);
  }
  async evaluate(expression) {
    const res = await this.cdp.send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, this.sessionId);
    if (res.exceptionDetails) {
      const d = res.exceptionDetails;
      throw new Error(`页面脚本异常: ${(d.exception && d.exception.description) || d.text || 'unknown'}`);
    }
    return res.result && res.result.value;
  }
  async grab(url, expr, { timeout = 45000, settle = 800 } = {}) {
    await this.cdp.send('Page.navigate', { url }, this.sessionId);
    if (settle > 0) await sleep(settle);
    const deadline = Date.now() + timeout;
    let last = [];
    while (Date.now() < deadline) {
      try {
        const value = await this.evaluate(expr);
        if (Array.isArray(value)) { last = value; if (value.length > 0) return value; }
      } catch (e) {
        if (/连接已关闭|closed/i.test(String(e && e.message))) throw e;
      }
      await sleep(500);
    }
    return last;
  }
}

/** 从 playwright Browser 拿 CDP websocket URL（Firefox 走 browser.newBrowserCDPSession） */
export async function cdpUrlFromBrowser(browser) {
  // camoufox/firefox 不支持 Browser.getVersion 的 ws；用 connectOverCDP 的端口更稳。
  // 这里返回 null，调用方改用 playwright API。
  return null;
}

/** 找系统 chromium（env > config > Termux/常见路径） */
export function findChromium() {
  if (process.env.CHROMIUM_PATH && fs.existsSync(process.env.CHROMIUM_PATH)) return process.env.CHROMIUM_PATH;
  if (config.chromiumPath && fs.existsSync(config.chromiumPath)) return config.chromiumPath;
  const guesses = [
    process.env.PREFIX ? path.join(process.env.PREFIX, 'bin', 'chromium') : '',
    process.env.PREFIX ? path.join(process.env.PREFIX, 'bin', 'chromium-browser') : '',
    '/data/data/com.termux/files/usr/bin/chromium',
    '/data/data/com.termux/files/usr/bin/chromium-browser',
    '/usr/bin/chromium', '/usr/bin/chromium-browser', '/usr/bin/google-chrome',
    process.env.PREFIX ? path.join(process.env.PREFIX, 'lib', 'chromium', 'chrome') : '',
    '/data/data/com.termux/files/usr/lib/chromium/chrome',
  ].filter(Boolean);
  return guesses.find((p) => fs.existsSync(p)) || '';
}

let _pw = null;
/** 加载 playwright-core（dist/native 优先，其次常规 node_modules） */
async function playwright() {
  if (_pw) return _pw;
  // playwright-core 只认 win32/darwin/linux，Termux 下 process.platform 是 android，
  // 加载时会直接抛 Unsupported platform: android。aarch64 Android 与 linux 行为一致，改掉即可。
  if (process.platform === 'android') {
    try { Object.defineProperty(process, 'platform', { value: 'linux' }); } catch { /* ignore */ }
  }
  const entry = path.join(NATIVE_DIR, 'node_modules', 'playwright-core', 'index.mjs');
  const candidates = [
    fs.existsSync(entry) ? pathToFileURL(entry).href : '',
    'playwright-core',
  ].filter(Boolean);
  let lastErr;
  for (const c of candidates) {
    try { _pw = await import(c); return _pw; } catch (e) { lastErr = e; }
  }
  throw new Error('playwright-core 未安装：' + (lastErr?.message || lastErr) + '（先 pnpm fetch:deps）');
}

/**
 * 用 playwright-core 驱动系统 chromium（aarch64/Termux 上没有 camoufox 二进制时的替代）。
 * 返回 playwright Browser，newContext/newPage/goto/evaluate 与 camoufox 一致。
 */
export async function launchChromium() {
  const exe = findChromium();
  if (!exe) throw new Error('找不到 chromium（pkg install chromium 或设 CHROMIUM_PATH）');
  const pw = await playwright();
  return await pw.chromium.launch({
    executablePath: exe,
    headless: config.headed !== true,
    args: [
      '--no-sandbox', '--disable-setuid-sandbox', '--disable-dev-shm-usage',
      '--disable-gpu', '--no-zygote', '--disable-features=Translate,BackForwardCache',
    ],
  });
}

/** 单例浏览器 */
let _browser = null;
export async function getBrowser() {
  if (_browser) return _browser;
  // 有系统 chromium 就优先用它（Android/aarch64 没有 camoufox 二进制）
  if (findChromium()) {
    try {
      _browser = await launchChromium();
      return _browser;
    } catch (e) {
      console.warn(`chromium 启动失败，尝试 camoufox：${e.message}`);
    }
  }
  _browser = await launchCamoufox();
  return _browser;
}
export async function closeBrowser() {
  if (_browser) { try { await _browser.close(); } catch { /* ignore */ } _browser = null; }
}
