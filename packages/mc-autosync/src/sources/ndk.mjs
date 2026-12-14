/**
 * Android NDK 镜像：官方 SDK 仓库清单 repository2-3.xml → 取最近 30 个 NDK 版本，
 * 全平台（linux/linux-arm64/macosx/windows）归档 → `Public/_cdnroot/execfile/android-ndk/<版本>/`。
 * 只上传、不写 R2、不建分享；每个文件传完即删本地。
 */
import fs from "node:fs";
import path from "node:path";
import { config, DL_DIR } from "../config.mjs";
import { publishFile, listCloudFiles } from "../pan.mjs";
import { fetchTimeout, pool, sleep } from "../util.mjs";
import { setProgress, clearProgress } from "../progress.mjs";

const XML_URL = "https://dl.google.com/android/repository/repository2-3.xml";
const REPO_ROOT = "https://dl.google.com/android/repository/";
const KEEP = 66;

function apiRoot() {
  return String(config.apiBase).replace(/\/+$/, "");
}

async function fetchText(url) {
  const mirrors = url.startsWith("https://")
    ? [url, `${apiRoot()}/${url}`]
    : [url];
  let lastErr;
  for (const m of mirrors) {
    for (let i = 1; i <= 2; i++) {
      try {
        const res = await fetchTimeout(
          m,
          { headers: { "User-Agent": "mc-autosync" } },
          30000,
        );
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return await res.text();
      } catch (e) {
        lastErr = e;
        await sleep(1000 * i);
      }
    }
  }
  throw lastErr || new Error("NDK 清单拉取失败");
}

function verTuple(v) {
  return String(v)
    .split(".")
    .map((n) => Number.parseInt(n, 10) || 0);
}
function verCmpDesc(a, b) {
  const A = verTuple(a);
  const B = verTuple(b);
  for (let i = 0; i < Math.max(A.length, B.length); i++) {
    const d = (B[i] || 0) - (A[i] || 0);
    if (d) return d;
  }
  return 0;
}

/** 解析 repository2-3.xml 里的 ndk remotePackage → Map<version, [{url,size}]> */
function parseNdk(xml) {
  const out = new Map();
  const pkgRe =
    /<remotePackage path="ndk;([^"]+)">([\s\S]*?)<\/remotePackage>/g;
  let m;
  while ((m = pkgRe.exec(xml))) {
    const ver = m[1];
    const body = m[2];
    const archives = [];
    const archRe = /<archive>([\s\S]*?)<\/archive>/g;
    let a;
    while ((a = archRe.exec(body))) {
      const block = a[1];
      const u = /<url>([^<]+)<\/url>/.exec(block);
      const s = /<size>(\d+)<\/size>/.exec(block);
      if (!u) continue;
      archives.push({ url: u[1], size: s ? Number(s[1]) : 0 });
    }
    if (archives.length) out.set(ver, archives);
  }
  return out;
}

/** 下载到暂存（.part 断点续传）+ 进度上报 */
async function downloadFile(url, dest, size, label = "") {
  const mirrors = url.startsWith("https://")
    ? [url, `${apiRoot()}/${url}`]
    : [url];
  fs.mkdirSync(path.dirname(dest), { recursive: true });
  if (fs.existsSync(dest) && (!size || fs.statSync(dest).size === size))
    return dest;
  const started = Date.now();
  let lastReport = 0;
  const total = size || 0;
  const key = label || dest;
  const report = (done, force = false) => {
    const now = Date.now();
    if (!force && now - lastReport < 1000) return;
    lastReport = now;
    const sec = Math.max(0.001, (now - started) / 1000);
    setProgress(key, {
      source: "ndk",
      name: key,
      done,
      total,
      connections: 1,
      speed: total ? Math.round(done / sec) : 0,
    });
  };
  try {
    let lastErr;
    for (const m of mirrors) {
      const part = `${dest}.part`;
      let start = fs.existsSync(part) ? fs.statSync(part).size : 0;
      if (size && start === size) {
        fs.renameSync(part, dest);
        return dest;
      }
      try {
        const headers = {
          "User-Agent": "mc-autosync",
          ...(start > 0 ? { Range: `bytes=${start}-` } : {}),
        };
        const res = await fetchTimeout(m, { headers }, 120000);
        if (!res.ok && res.status !== 206)
          throw new Error(`下载 HTTP ${res.status}`);
        const ws = fs.createWriteStream(part, {
          flags: start > 0 && res.status === 206 ? "a" : "w",
        });
        let got = start;
        report(got, true);
        try {
          for await (const chunk of res.body) {
            got += chunk.length;
            if (!ws.write(chunk)) await new Promise((r) => ws.once("drain", r));
            report(got);
          }
          await new Promise((resolve, reject) => {
            ws.end(resolve);
            ws.on("error", reject);
          });
        } catch (e) {
          ws.destroy();
          throw e;
        }
        const actual = fs.statSync(part).size;
        if (size && actual !== size)
          throw new Error(`大小不符 ${actual}/${size}`);
        fs.renameSync(part, dest);
        report(actual, true);
        return dest;
      } catch (e) {
        lastErr = e;
      }
    }
    throw lastErr;
  } finally {
    clearProgress(key);
  }
}

export async function syncNdk() {
  const t0 = Date.now();
  const xml = await fetchText(XML_URL);
  const all = parseNdk(xml);
  const versions = [...all.keys()].sort(verCmpDesc).slice(0, KEEP);
  console.log(`  [ndk] 上游 ${all.size} 个版本，取最近 ${versions.length} 个`);

  const scanKey = "ndk · 检查云盘目录";
  const tasks = [];
  for (let i = 0; i < versions.length; i++) {
    const ver = versions[i];
    const folder = `Public/_cdnroot/execfile/android-ndk/${ver}`;
    setProgress(scanKey, {
      source: "ndk",
      name: scanKey,
      done: i,
      total: versions.length,
      connections: 1,
      speed: 0,
    });
    const existing = new Map(
      (await listCloudFiles(folder)).map((o) => [o.name, o]),
    );
    for (const ar of all.get(ver)) {
      const name = ar.url.split("/").pop();
      const hit = existing.get(name);
      if (hit && Number(hit.size) === ar.size) continue;
      tasks.push({ ver, folder, name, url: REPO_ROOT + ar.url, size: ar.size });
    }
  }
  clearProgress(scanKey);
  console.log(`  [ndk] 待传 ${tasks.length} 个文件`);

  const updates = [];
  await pool(tasks, 2, async (t) => {
    const dest = path.join(DL_DIR, "ndk", t.ver, t.name);
    try {
      await downloadFile(t.url, dest, t.size, `ndk · ${t.ver}/${t.name}`);
      const pub = await publishFile(dest, t.folder, t.name, { share: false });
      fs.rmSync(dest, { force: true });
      updates.push({
        ok: true,
        name: `${t.ver}/${t.name}`,
        size: pub.size,
        skipped: pub.skipped,
      });
    } catch (e) {
      updates.push({ ok: false, name: `${t.ver}/${t.name}`, error: e.message });
    }
  });

  return { id: "ndk", updates, ms: Date.now() - t0 };
}
