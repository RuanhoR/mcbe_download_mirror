/**
 * JDK 全量镜像（优先 Oracle 不可自动化：归档需登录/同意许可，且无公开列表 API）。
 * 实际走 Adoptium Temurin 的 GitHub releases：8/11/17/21/25 五个仓库并行，
 * 全量 tag、全资产 → `Public/_cdnroot/execfile/jdk/<tag>/`，只上传、不写 R2、不建分享。
 */
import { syncGithubSource } from './github.mjs';

const REPOS = [
  'adoptium/temurin8-binaries',
  'adoptium/temurin11-binaries',
  'adoptium/temurin17-binaries',
  'adoptium/temurin21-binaries',
  'adoptium/temurin25-binaries',
];

export async function syncJdk() {
  const t0 = Date.now();
  const results = await Promise.all(REPOS.map((repo) => {
    const id = `jdk-${repo.split('/')[1].replace(/-binaries$/, '')}`;
    return syncGithubSource({
      id,
      repo,
      folder: 'Public/_cdnroot/execfile/jdk',
      limit: Infinity,
      concurrency: 2,
    }).catch((e) => ({ id, updates: [{ ok: false, name: id, error: e.message }], ms: 0 }));
  }));
  return {
    id: 'jdk',
    updates: results.flatMap((r) => r.updates || []),
    ms: Date.now() - t0,
    sub: results.map((r) => r.id),
  };
}
