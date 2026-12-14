/**
 * 139 云盘上传 + 分享：复用 cf-worker-api 的 139pan.mjs / share139.cjs（已放 vendor）。
 * 走纯 HTTP 通道，不依赖 mCloud 客户端——Linux 可用。
 */
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { config, DATA_DIR } from './config.mjs';
import * as mod139 from './vendor/139pan.mjs';
import share139Default from './vendor/share139.cjs';

const share139 = share139Default?.default || share139Default;

let _api = null;
let _initializing = null;

/** 初始化 139 客户端（authorization 来自构建内联的 config）；并发调用共用同一个初始化 Promise */
export async function openPan() {
  if (_api) return _api;
  if (_initializing) return _initializing;
  _initializing = (async () => {
    const auth = config.yidongAuth;
    if (!auth) throw new Error('缺 yidongAuth：先跑 pnpm prepare 生成 config.json，或设 YIDONG_AUTH');

    // 注入 client factory 给 share139.cjs
    globalThis.__MC139_CLIENT_FACTORY__ = async () => _api;

    const client = new mod139.Yun139Client({
      type: 'personal_new',
      authorization: auth,
      verifyOnInit: false,
      userDomainId: config.userDomainId || undefined,
      onPersist: (snapshot) => {
        try { fs.writeFileSync(path.join(DATA_DIR, 'pan-auth.txt'), snapshot.authorization); } catch { /* ignore */ }
      },
    });
    await client.init();
    try { await client.refreshToken(); } catch { await client.refreshToken(true); }

    const file = new mod139.Yun139File(client);
    _api = { client, file, upload: new mod139.Yun139Upload(client, file), mod: mod139 };
    return _api;
  })();
  try {
    return await _initializing;
  } catch (e) {
    _initializing = null;
    throw e;
  }
}

/** 'mcbe/pc' → 逐级找目录（缺的建） */
export async function ensureDir(file, folder) {
  let dir = file.rootObject();
  for (const seg of folder.split('/').filter(Boolean)) {
    let hit = (await file.list(dir)).find((o) => o.name === seg && o.isFolder);
    if (!hit) {
      await file.mkdir(dir, seg);
      for (let i = 0; i < 20 && !hit; i++) {
        await new Promise((r) => setTimeout(r, 800));
        hit = (await file.list(dir)).find((o) => o.name === seg && o.isFolder);
      }
      if (!hit) throw new Error(`创建目录 ${folder}/${seg} 后仍查不到`);
    }
    dir = hit;
  }
  return dir;
}

export async function findFile(file, dir, name) {
  return (await file.list(dir)).find((o) => o.name === name && !o.isFolder) ?? null;
}

/** 列出云盘目录下的文件（目录不存在会自动创建，返回 []） */
export async function listCloudFiles(folder) {
  const api = await openPan();
  const dir = await ensureDir(api.file, folder);
  return (await api.file.list(dir)).filter((o) => !o.isFolder);
}

/** 本地文件 → 139 上传流 */
function localStream(localPath, name) {
  const size = fs.statSync(localPath).size;
  return {
    name,
    size,
    async read(offset, length) {
      const fd = fs.openSync(localPath, 'r');
      try {
        const buf = Buffer.alloc(length);
        const n = fs.readSync(fd, buf, 0, length, offset);
        return new Uint8Array(buf.buffer, buf.byteOffset, n);
      } finally { fs.closeSync(fd); }
    },
    async hashSha256() {
      const hash = crypto.createHash('sha256');
      await new Promise((resolve, reject) => {
        const s = fs.createReadStream(localPath);
        s.on('data', (c) => hash.update(c));
        s.on('end', resolve);
        s.on('error', reject);
      });
      return hash.digest('hex');
    },
  };
}

/** 上传（同尺寸已存在则跳过），返回带 id 的对象 */
export async function uploadFile(api, dir, localPath, name = path.basename(localPath)) {
  const size = fs.statSync(localPath).size;
  const exist = await findFile(api.file, dir, name);
  if (exist && Number(exist.size) === size) return { obj: exist, skipped: true };
  await api.upload.put(dir, localStream(localPath, name), {});
  for (let i = 0; i < 30; i++) {
    const hit = await findFile(api.file, dir, name);
    if (hit) return { obj: hit, skipped: false };
    await new Promise((r) => setTimeout(r, 2000));
  }
  throw new Error(`上传后云盘迟迟没出现 ${name}`);
}

/** 建分享链接 */
export async function shareFile(api, obj, name) {
  const cred = {
    authorization: api.client.getAuthorization(),
    userDomainId: api.client.getUserDomainId?.() || config.userDomainId || '',
  };
  const res = await share139.share(cred, {
    contentIds: [obj.id],
    name,
    client: api.client,
  });
  return res.url ? res : { ...res, url: res.linkUrl || '' };
}

/**
 * 一步到位：上传到本地文件夹（默认建分享）。
 * 只有 mcbe / mcpc 需要分享，7zip / launcher 传 share:false 只上传不建分享。
 */
export async function publishFile(localPath, folder, name = path.basename(localPath), { share = true } = {}) {
  const api = await openPan();
  const dir = await ensureDir(api.file, folder);
  const { obj, skipped } = await uploadFile(api, dir, localPath, name);
  const url = share ? (await shareFile(api, obj, name)).url : '';
  return { url, id: obj.id, size: fs.statSync(localPath).size, skipped, name };
}
