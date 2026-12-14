#!/usr/bin/env node
/**
 * 生成 https://127.0.0.1:28319/callback 用的自签证书。
 *
 * SAN 里必须同时有 IP:127.0.0.1 与 DNS:localhost，否则现代浏览器不认。
 * 优先 openssl（Git Bash / 大多数开发机都有），没有就退回 Windows 自带的
 * New-SelfSignedCertificate + Export-PfxCertificate。
 *
 *   node scripts/make-cert.mjs --force   强制重新生成
 * 生成的 pfx/cer 只用于本机环回，不进版本库（见 .gitignore）。
 */
'use strict';

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const RES = path.join(__dirname, '..', 'resources');
const PFX = path.join(RES, 'localhost.pfx');
const CER = path.join(RES, 'localhost.cer');
const PASSWORD = 'mcdownload-local-oauth';
const FORCE = process.argv.includes('--force');

fs.mkdirSync(RES, { recursive: true });
if (!FORCE && fs.existsSync(PFX) && fs.existsSync(CER)) {
  console.log('本地回调证书已存在，跳过（--force 可强制重建）');
  process.exit(0);
}

function tryOpenssl() {
  const key = path.join(RES, 'localhost.key.tmp');
  const pem = path.join(RES, 'localhost.pem.tmp');
  const a = spawnSync('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-sha256', '-days', '3650',
    '-nodes', '-keyout', key, '-out', pem, '-subj', '/CN=127.0.0.1',
    '-addext', 'subjectAltName=DNS:localhost,IP:127.0.0.1'], { encoding: 'utf8', windowsHide: true });
  if (a.error || a.status !== 0) return false;
  const b = spawnSync('openssl', ['pkcs12', '-export', '-out', PFX, '-inkey', key, '-in', pem,
    '-passout', 'pass:' + PASSWORD], { encoding: 'utf8', windowsHide: true });
  fs.copyFileSync(pem, CER);
  fs.rmSync(key, { force: true });
  fs.rmSync(pem, { force: true });
  return !(b.error || b.status !== 0);
}

function tryPowerShell() {
  const script = [
    "$ErrorActionPreference='Stop'",
    `$res = ${JSON.stringify(RES)}`,
    "$c = New-SelfSignedCertificate -DnsName 'localhost' -TextExtension @('2.5.29.17={text}DNS=localhost&IPAddress=127.0.0.1') -CertStoreLocation 'Cert:\\CurrentUser\\My' -FriendlyName 'MCDownload Local OAuth Callback' -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(10)",
    `$pwd = ConvertTo-SecureString -String ${JSON.stringify(PASSWORD)} -Force -AsPlainText`,
    "Export-PfxCertificate -Cert $c -FilePath (Join-Path $res 'localhost.pfx') -Password $pwd | Out-Null",
    "Export-Certificate -Cert $c -FilePath (Join-Path $res 'localhost.cer') | Out-Null",
    'Remove-Item -Path $c.PSPath -Force',
  ].join('; ');
  const r = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', script],
    { encoding: 'utf8', windowsHide: true });
  if (r.error || r.status !== 0) {
    console.error((r.stdout || '') + (r.stderr || ''));
    return false;
  }
  return true;
}

const ok = tryOpenssl() || tryPowerShell();
if (!ok || !fs.existsSync(PFX) || !fs.existsSync(CER)) {
  console.error('证书生成失败：请安装 openssl，或在 Windows PowerShell 5.1+ 下重试');
  process.exit(1);
}
console.log(`已生成 ${path.relative(path.join(__dirname, '..'), PFX)}（SAN: IP 127.0.0.1 / DNS localhost）`);
