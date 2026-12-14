#!/usr/bin/env node
/**
 * 调试端口客户端：跟客户端里的 DebugBridge（127.0.0.1 TCP，一行一条命令）通信。
 *
 * 为什么不模拟鼠标：模拟点击会抢用户的鼠标，还可能点到被别的窗口盖住的位置。
 * 走这个端口，导航/进详情/截图全在进程内完成，用户鼠标一动不动。
 *
 * 用法：
 *   node scripts/devctl.mjs start          # 带 --debug-port 启动客户端（不重建）
 *   node scripts/devctl.mjs start --build  # 先构建再启动
 *   node scripts/devctl.mjs state
 *   node scripts/devctl.mjs nav "Java 版"
 *   node scripts/devctl.mjs java.section 0
 *   node scripts/devctl.mjs java.versions
 *   node scripts/devctl.mjs java.open 1.21.4
 *   node scripts/devctl.mjs java.install 1.21.4 fabric
 *   node scripts/devctl.mjs shot [文件路径]
 *   node scripts/devctl.mjs find 版本
 *   node scripts/devctl.mjs log 40
 *   node scripts/devctl.mjs kill
 */
'use strict';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const WIN = path.join(__dirname, '..');
const EXE = path.join(WIN, 'bin', 'MCDownload.Client.exe');
const DATA = path.join(process.env.LOCALAPPDATA || os.homedir(), 'MCDownload', 'Client');
const PORT_FILE = path.join(DATA, 'debug-port.txt');
const DEFAULT_PORT = 17900;

const argv = process.argv.slice(2);
const flags = argv.filter((a) => a.startsWith('--'));
const args = argv.filter((a) => !a.startsWith('--'));
const cmd = args[0] || 'state';
const portFlag = (flags.find((f) => f.startsWith('--port=')) || '').split('=')[1];
const PORT = Number(portFlag || process.env.MCD_DEBUG_PORT || DEFAULT_PORT);

function readPortFile() {
  try {
    const n = Number(fs.readFileSync(PORT_FILE, 'utf8').trim());
    return Number.isFinite(n) && n > 0 ? n : 0;
  } catch {
    return 0;
  }
}

function send(line, port = PORT, timeout = 15000) {
  return new Promise((resolve, reject) => {
    const sock = net.createConnection({ host: '127.0.0.1', port }, () => sock.write(line + '\n'));
    let buf = '';
    const timer = setTimeout(() => {
      sock.destroy();
      reject(new Error(`端口 ${port} 无响应（客户端没起来？或者没带 --debug-port）`));
    }, timeout);
    sock.on('data', (d) => {
      buf += d.toString('utf8');
      const nl = buf.indexOf('\n');
      if (nl >= 0) {
        clearTimeout(timer);
        sock.end();
        resolve(buf.slice(0, nl));
      }
    });
    sock.on('error', (e) => {
      clearTimeout(timer);
      reject(e);
    });
  });
}

async function waitReady(port, ms = 25000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    try {
      await send('ping', port, 800);
      return true;
    } catch {
      await new Promise((r) => setTimeout(r, 300));
    }
  }
  return false;
}

function pretty(raw) {
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return raw;
  }
}

async function main() {
  if (cmd === 'start') {
    if (flags.includes('--build')) {
      const r = spawnSync(process.execPath, [path.join(__dirname, 'build.mjs')], { stdio: 'inherit', cwd: WIN });
      if (r.status !== 0) process.exit(r.status || 1);
    }
    if (!fs.existsSync(EXE)) {
      console.error('找不到 ' + EXE + '，先 npm run build');
      process.exit(1);
    }
    try {
      await send('ping', PORT, 400);
      console.log(`客户端已在运行，调试端口 ${PORT}`);
      return;
    } catch {
      /* 没在跑，继续启动 */
    }
    try {
      fs.unlinkSync(PORT_FILE);
    } catch {}
    const child = spawn(EXE, [`--debug-port=${PORT}`], {
      cwd: path.dirname(EXE),
      detached: true,
      stdio: 'ignore',
      windowsHide: false,
    });
    child.unref();
    const ok = await waitReady(PORT);
    if (!ok) {
      console.error('客户端启动了但调试端口没通，看 ' + path.join(DATA, 'logs', 'client.log'));
      process.exit(2);
    }
    console.log(`已启动，调试端口 ${readPortFile() || PORT}`);
    return;
  }

  // 没指定 --port 时优先用端口文件里记的实际端口
  const port = portFlag ? PORT : readPortFile() || PORT;
  let line = [cmd, ...args.slice(1)].join(' ');
  const raw = await send(line, port);
  console.log(pretty(raw));
  if (cmd === 'kill') console.log('已请求退出');
}

main().catch((e) => {
  console.error('失败：' + e.message);
  process.exit(1);
});
