/**
 * R2 同步：走 S3 协议（AWS SigV4 手写签名，零第三方依赖）。
 * 读写 pub/mcdownload.data.json（统一格式 v2）。
 *
 * 长期 Access Key / Secret / Endpoint / Region 由 prepare.mjs 预构建写进
 * config.json，构建时内联进 bundle——运行时纯 fetch，无 wrangler / OAuth。
 */
import crypto from 'node:crypto';
import { config } from './config.mjs';
import { fetchTimeout } from './util.mjs';

function sha256(buf) {
  return crypto.createHash('sha256').update(buf).digest('hex');
}
function hmac(key, data) {
  return crypto.createHmac('sha256', key).update(data).digest();
}
function amzDate(d) {
  return d.toISOString().replace(/[:-]|\.\d{3}/g, '');
}

/** AWS SigV4 签名头 */
function signHeaders(method, url, bodyBuf) {
  const { r2AccessKey: ak, r2SecretKey: sk, r2Region: region } = config;
  if (!ak || !sk) throw new Error('R2 S3 凭据未配置（prepare 写入 r2AccessKey/r2SecretKey）');
  const amz = amzDate(new Date());
  const date = amz.slice(0, 8);
  const payloadHash = sha256(bodyBuf || Buffer.alloc(0));

  const u = new URL(url);
  const canonicalReq = [
    method,
    u.pathname || '/',
    u.searchParams.toString(), // URLSearchParams 已按 key 排序
    `host:${u.host}\nx-amz-content-sha256:${payloadHash}\nx-amz-date:${amz}\n`,
    'host;x-amz-content-sha256;x-amz-date',
    payloadHash,
  ].join('\n');

  const scope = `${date}/${region}/s3/aws4_request`;
  const stringToSign = [
    'AWS4-HMAC-SHA256',
    amz,
    scope,
    sha256(Buffer.from(canonicalReq, 'utf8')),
  ].join('\n');

  const kDate = hmac(`AWS4${sk}`, date);
  const kRegion = hmac(kDate, region);
  const kService = hmac(kRegion, 's3');
  const kSigning = hmac(kService, 'aws4_request');
  const sig = crypto.createHmac('sha256', kSigning).update(stringToSign).digest('hex');

  return {
    'x-amz-content-sha256': payloadHash,
    'x-amz-date': amz,
    Authorization: `AWS4-HMAC-SHA256 Credential=${ak}/${scope}, SignedHeaders=host;x-amz-content-sha256;x-amz-date, Signature=${sig}`,
  };
}

function objectUrl() {
  const ep = config.r2Endpoint.replace(/\/+$/, '');
  const key = config.r2Key.replace(/^\/+/, '');
  return `${ep}/${config.r2Bucket}/${key}`;
}

async function s3Fetch(method, bodyBuf, timeoutMs) {
  const url = objectUrl();
  const headers = signHeaders(method, url, bodyBuf);
  return fetchTimeout(url, {
    method,
    headers,
    ...(bodyBuf ? { body: bodyBuf } : {}),
  }, timeoutMs);
}

/** 读整份统一数据，不存在返回 null */
export async function readUnified() {
  const res = await s3Fetch('GET', null, 60000);
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`R2 S3 GET HTTP ${res.status}: ${(await res.text()).slice(0, 200)}`);
  return await res.json();
}

/** 写整份（PUT） */
export async function writeUnified(data) {
  const buf = Buffer.from(JSON.stringify(data), 'utf8');
  const res = await s3Fetch('PUT', buf, 120000);
  if (!res.ok) throw new Error(`R2 S3 PUT HTTP ${res.status}: ${(await res.text()).slice(0, 200)}`);
}

/** 读-改-写：只更新指定段，其他段原样保留 */
export async function patchSection(section, updater) {
  let data = await readUnified();
  if (!data || data.v !== 2) data = toUnified(data || {});
  const next = updater(data[section] || { _source: '' });
  data[section] = next;
  data.at = new Date().toISOString();
  await writeUnified(data);
  return data;
}

/** legacy → v2（与 cf-worker-api/scripts/lib/unified.cjs 同构，精简版） */
export function toUnified(data) {
  if (data && data.v === 2) return data;
  const out = { v: 2, at: data?.at || new Date().toISOString() };
  for (const k of ['share', 'legacy', 'mcpeX86', 'dropOreUi', '_meta']) {
    if (data?.[k]) out[k] = data[k];
  }
  for (const k of ['mcbe', 'mcpc', 'fcl', 'axolotl', 'bds']) {
    if (data?.[k]) out[k] = data[k];
  }
  return out;
}
