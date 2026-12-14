#!/usr/bin/env node
/**
 * 预构建：收集凭据 → 写 config.json（供 build.mjs 内联进 bundle）。
 *
 * 来源优先级：环境变量 > 已有 config.json > 内置默认值 / 本机文件。
 *   - 139 授权串：YIDONG_AUTH > config > cf-worker-api/scripts/data/pan-auth.txt
 *   - userDomainId：YIDONG_USER_DOMAIN_ID > config > mCloud 日志
 *   - R2 S3：R2_ACCESS_KEY / R2_SECRET_KEY / R2_ENDPOINT / R2_REGION / R2_BUCKET
 *            > config > 内置默认值（用户提供的长期密钥）
 *
 * config.json 已 gitignore——密钥只进构建产物，不进仓库。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const CONFIG_PATH = path.join(ROOT, 'config.json');
const CF_DATA = path.join(ROOT, '..', 'cf-worker-api', 'scripts', 'data');

// 用户提供的 R2 S3 长期凭据（构建时内联；env 可覆盖）
const R2_DEFAULTS = {
  r2AccessKey: '',
  r2SecretKey: '',
  r2Endpoint: '',
  r2Region: 'auto',
  r2Bucket: 'pub',
};
const R2_ENV = {
  r2AccessKey: 'R2_ACCESS_KEY', r2SecretKey: 'R2_SECRET_KEY',
  r2Endpoint: 'R2_ENDPOINT', r2Region: 'R2_REGION', r2Bucket: 'R2_BUCKET',
};

function readIf(p) {
  try { return fs.readFileSync(p, 'utf8').trim(); } catch { return ''; }
}
function readJson(p) {
  try { return JSON.parse(fs.readFileSync(p, 'utf8')); } catch { return {}; }
}
function findUserDomainId() {
  for (const p of [
    'D:/移动云盘/mCloud/log/main.log',
    path.join(process.env.LOCALAPPDATA || '', '移动云盘/mCloud/log/main.log'),
  ]) {
    const all = [...readIf(p).matchAll(/"userDomainId":"([^"]+)"/g)].map((m) => m[1]);
    if (all.length) return all[all.length - 1];
  }
  return '';
}

const existing = readJson(CONFIG_PATH);
const out = { ...existing };

out.yidongAuth =
  process.env.YIDONG_AUTH || existing.yidongAuth || readIf(path.join(CF_DATA, 'pan-auth.txt'));
out.userDomainId =
  process.env.YIDONG_USER_DOMAIN_ID || existing.userDomainId || findUserDomainId();
out.githubToken = process.env.GITHUB_TOKEN || existing.githubToken || '';
out.qaiuCookie = process.env.QAIU_COOKIE || existing.qaiuCookie || '';

// R2 S3：env > 已有 config > 内置默认
for (const [key, def] of Object.entries(R2_DEFAULTS)) {
  out[key] = process.env[R2_ENV[key]] || existing[key] || def;
}

fs.writeFileSync(CONFIG_PATH, JSON.stringify(out, null, 2), 'utf8');

const redact = (s) => (s ? `${s.slice(0, 8)}…(${s.length})` : '<空>');
console.log('config.json 已生成（构建时内联进 bundle）：');
console.log('  yidongAuth    ', redact(out.yidongAuth));
console.log('  userDomainId  ', redact(out.userDomainId));
console.log('  r2AccessKey   ', redact(out.r2AccessKey));
console.log('  r2SecretKey   ', redact(out.r2SecretKey));
console.log('  r2Endpoint    ', out.r2Endpoint);
console.log('  r2Region      ', out.r2Region);
console.log('  r2Bucket      ', out.r2Bucket);
console.log('  githubToken   ', redact(out.githubToken));
console.log('  qaiuCookie    ', redact(out.qaiuCookie));
