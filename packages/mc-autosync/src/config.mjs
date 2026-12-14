/**
 * 配置：优先级 内置构建配置(构建时内联) > 环境变量 > 外部 config.json > 默认值。
 *
 * token 由 `pnpm prepare` 预构建脚本从本机凭据（139 pan-auth / R2 S3 密钥）
 * /环境变量收集后写入 config.json，构建时 rolldown 把 config.json 内联成
 * __BUILTIN_CONFIG__ 常量——dist/bundle.js 是自包含单文件，拷到 Linux 即可跑。
 * R2 走 S3 协议（SigV4 手写签名），长期 Access Key 内联，无 wrangler/OAuth。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
/** bundle 运行时 __dirname=dist，包根是 ..；源码运行时 __dirname=src，包根也是 .. */
export const ROOT = path.resolve(__dirname, '..');
export const DIST_DIR = path.join(ROOT, 'dist');
export const NATIVE_DIR = path.join(DIST_DIR, 'native');
export const STATE_DIR = process.env.STATE_DIR || path.join(ROOT, 'state');
export const DATA_DIR = path.join(STATE_DIR, 'data');
export const LOG_DIR = path.join(STATE_DIR, 'logs');
export const DL_DIR = path.join(STATE_DIR, 'downloads');

const ENV_MAP = {
  port: 'PORT', host: 'HOST', cronHour: 'SYNC_HOUR', cronMinute: 'SYNC_MINUTE',
  noSchedule: 'NO_SCHEDULE', ghProxy: 'GH_PROXY', githubToken: 'GITHUB_TOKEN',
  apiBase: 'API_BASE', mcarcBase: 'MCARC_BASE', mcappxDataUrl: 'MCAPPX_DATA_URL',
  qaiuBase: 'QAIU_BASE', qaiuCookie: 'QAIU_COOKIE', yidongAuth: 'YIDONG_AUTH', userDomainId: 'YIDONG_USER_DOMAIN_ID',
  r2AccessKey: 'R2_ACCESS_KEY', r2SecretKey: 'R2_SECRET_KEY',
  r2Endpoint: 'R2_ENDPOINT', r2Region: 'R2_REGION',
  r2Bucket: 'R2_BUCKET', r2Key: 'MCDOWNLOAD_R2_KEY',
  browserPath: 'CAMOUFOX_BINARY_PATH', headed: 'HEADED', browserOs: 'CAMOU_OS',
  chromiumPath: 'CHROMIUM_PATH',
  sources: 'SOURCES', pendingSources: 'PENDING_SOURCES', quarkShares: 'QUARK_SHARES',
};

const DEFAULTS = {
  port: 8787,
  host: '0.0.0.0',
  cronHour: 4,
  cronMinute: 0,
  noSchedule: false,
  ghProxy: 'https://gh-proxy.com',
  githubToken: '',
  apiBase: 'https://a.p.z.ruanhor.dpdns.org',
  mcarcBase: 'https://api.mcarc.top',
  mcappxDataUrl: 'https://data.mcappx.com/v2/bedrock.json',
  qaiuBase: 'https://lz.qaiu.top',
  qaiuCookie: '',
  yidongAuth: '',
  userDomainId: '',
  r2AccessKey: '',
  r2SecretKey: '',
  r2Endpoint: '',
  r2Region: 'auto',
  r2Bucket: 'pub',
  r2Key: 'mcdownload.data.json',
  browserPath: '',
  chromiumPath: '',
  headed: false,
  browserOs: 'windows',
  sources: ['7zip', 'launcher', 'mcbe', 'mcpc', 'bds', 'tools'],
  pendingSources: ['nushell', 'jdk', 'ndk'],
  quarkShares: [],
};

/** 构建时由 esbuild define 注入；源码直跑时是 undefined。 */
function builtin() {
  try {
    // eslint-disable-next-line no-undef
    return typeof __BUILTIN_CONFIG__ !== 'undefined' ? __BUILTIN_CONFIG__ : {};
  } catch {
    return {};
  }
}

function loadExternalFile() {
  for (const p of [path.join(ROOT, 'config.json'), path.join(DIST_DIR, 'config.json')]) {
    try {
      if (fs.existsSync(p)) return JSON.parse(fs.readFileSync(p, 'utf8'));
    } catch { /* ignore */ }
  }
  return {};
}

function bool(v) {
  if (typeof v === 'boolean') return v;
  return /^(1|true|yes)$/i.test(String(v ?? ''));
}

const builtinCfg = builtin();
const externalCfg = loadExternalFile();
const cfg = { ...DEFAULTS };
for (const key of Object.keys(DEFAULTS)) {
  const envName = ENV_MAP[key];
  // 优先级：环境变量 > 内联(构建token) > 外部文件
  let raw;
  if (process.env[envName] !== undefined) raw = process.env[envName];
  else if (builtinCfg[key] !== undefined) raw = builtinCfg[key];
  else if (externalCfg[key] !== undefined) raw = externalCfg[key];
  if (raw === undefined) continue;
  if (key === 'port' || key === 'cronHour' || key === 'cronMinute') cfg[key] = Number(raw);
  else if (key === 'noSchedule' || key === 'headed') cfg[key] = bool(raw);
  else if (key === 'sources' || key === 'pendingSources') cfg[key] = Array.isArray(raw) ? raw : String(raw).split(',').map((s) => s.trim()).filter(Boolean);
  else if (key === 'quarkShares') {
    if (Array.isArray(raw)) cfg[key] = raw;
    else if (typeof raw === 'string' && raw) {
      try { cfg[key] = JSON.parse(raw); } catch { cfg[key] = raw.split(',').map((u) => ({ url: u.trim(), target: 'mcpc' })).filter((x) => x.url); }
    }
  }
  else cfg[key] = String(raw);
}

for (const dir of [STATE_DIR, DATA_DIR, LOG_DIR, DL_DIR]) {
  fs.mkdirSync(dir, { recursive: true });
}

export const config = cfg;
export default cfg;
