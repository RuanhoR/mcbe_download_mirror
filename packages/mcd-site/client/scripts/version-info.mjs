#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

export const CLIENT_DIR = path.join(path.dirname(fileURLToPath(import.meta.url)), '..');
export const INFO_FILE = path.join(CLIENT_DIR, 'mcdonload.version.info.json');
export const R2_INFO_KEY = 'mcdonload.version.info.json';
const BUCKET = 'pub';
const WRANGLER_BIN = path.join(CLIENT_DIR, '..', 'node_modules', 'wrangler', 'bin', 'wrangler.js');

export const ARTIFACTS = {
  win: {
    file: 'mcdownload.client.win.exe',
    local: path.join(CLIENT_DIR, 'win', 'bin', 'MCDownload.Client.exe'),
    contentType: 'application/octet-stream',
  },
  android: {
    file: 'mcdownload.client.android.apk',
    local: path.join(CLIENT_DIR, 'android', 'bin', 'MCBE TOOL.apk'),
    contentType: 'application/vnd.android.package-archive',
  },
};

export function hashFile(file) {
  const buf = fs.readFileSync(file);
  return {
    size: buf.length,
    sha256: crypto.createHash('sha256').update(buf).digest('hex'),
    md5: crypto.createHash('md5').update(buf).digest('hex'),
  };
}

export function readInfo() {
  if (!fs.existsSync(INFO_FILE)) {
    throw new Error(`找不到 ${INFO_FILE}`);
  }
  return JSON.parse(fs.readFileSync(INFO_FILE, 'utf8'));
}

export function writeInfo(info) {
  fs.writeFileSync(INFO_FILE, JSON.stringify(info, null, 2) + '\n', 'utf8');
}

function nextVersion(previous) {
  const now = new Date();
  const day = `${now.getFullYear()}${String(now.getMonth() + 1).padStart(2, '0')}${String(now.getDate()).padStart(2, '0')}`;
  if (previous && typeof previous.version === 'string' && previous.version.startsWith(`${day}-`)) {
    const n = Number(previous.version.slice(day.length + 1));
    if (Number.isFinite(n)) return `${day}-${n + 1}`;
  }
  return `${day}-1`;
}

export function refresh(platform) {
  const artifact = ARTIFACTS[platform];
  if (!artifact) throw new Error(`未知平台：${platform}`);
  if (!fs.existsSync(artifact.local)) {
    throw new Error(`找不到 ${artifact.local}`);
  }
  const info = readInfo();
  const hashes = hashFile(artifact.local);
  if (hashes.size < 1024) {
    throw new Error(`${artifact.local} 只有 ${hashes.size} 字节，多半是构建出错了`);
  }
  const previous = info.platforms[platform];
  const unchanged = previous && previous.sha256 === hashes.sha256 && previous.md5 === hashes.md5 && previous.version;
  info.platforms[platform] = {
    version: unchanged ? previous.version : nextVersion(previous),
    file: artifact.file,
    size: hashes.size,
    sha256: hashes.sha256,
    md5: hashes.md5,
  };
  info.updatedAt = new Date().toISOString();
  writeInfo(info);
  return info.platforms[platform];
}

export function uploadToR2(localFile, r2Key, contentType) {
  const r = spawnSync(
    process.execPath,
    [WRANGLER_BIN, 'r2', 'object', 'put', `${BUCKET}/${r2Key}`, `--file=${localFile}`,
      `--content-type=${contentType}`, '--remote'],
    { encoding: 'utf8', windowsHide: true, shell: false, cwd: CLIENT_DIR },
  );
  if (r.error) throw new Error(`wrangler 无法启动：${r.error.message}`);
  if (r.status !== 0) {
    console.error((r.stdout || '') + (r.stderr || ''));
    throw new Error(`上传失败（exit ${r.status}）：${BUCKET}/${r2Key}`);
  }
  return (r.stdout || '').trim();
}

export function uploadInfo() {
  return uploadToR2(INFO_FILE, R2_INFO_KEY, 'application/json');
}

const invokedPath = process.argv[1] ? path.resolve(process.argv[1]) : '';
if (invokedPath === path.resolve(fileURLToPath(import.meta.url))) {
  try {
    const args = process.argv.slice(2);
    const check = args.includes('--check');
    const upload = args.includes('--upload');
    const selected = args.filter((a) => a === 'win' || a === 'android');
    const targets = selected.length ? selected : ['win', 'android'];
    for (const platform of targets) {
      if (!fs.existsSync(ARTIFACTS[platform].local)) {
        console.log(`跳过 ${platform}：没有本地产物 ${ARTIFACTS[platform].local}`);
        continue;
      }
      const meta = check
        ? hashFile(ARTIFACTS[platform].local)
        : refresh(platform);
      console.log(`${platform} ${meta.version || ''} ${meta.size} bytes sha256=${meta.sha256} md5=${meta.md5}`);
    }
    if (!check) {
      console.log(`写入 ${path.relative(CLIENT_DIR, INFO_FILE)}`);
      if (upload) {
        console.log(uploadInfo());
        console.log(`https://file-s3.wei.qzz.io/${R2_INFO_KEY}`);
      }
    }
  } catch (err) {
    console.error(err.message || err);
    process.exitCode = 1;
  }
}
