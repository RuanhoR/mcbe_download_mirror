#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { ARTIFACTS, refresh, uploadToR2, uploadInfo } from '../../scripts/version-info.mjs';

const artifact = ARTIFACTS.android;

function main() {
  if (!fs.existsSync(artifact.local)) {
    throw new Error(`找不到 ${artifact.local}\n先跑：pnpm client:android:build`);
  }
  const meta = refresh('android');
  console.log(`上传 ${path.basename(artifact.local)}（${(meta.size / 1024 / 1024).toFixed(1)} MB）→ pub/${artifact.file}`);
  console.log(uploadToR2(artifact.local, artifact.file, artifact.contentType));
  uploadInfo();
  console.log(`版本信息：https://file-s3.wei.qzz.io/mcdonload.version.info.json?v=${meta.version}`);
}

try {
  main();
} catch (err) {
  console.error(err.message || err);
  process.exitCode = 1;
}
