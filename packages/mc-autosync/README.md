# mc-autosync

Linux 定时更新器：每天 04:00 检查 **7zip / launcher / mcbe apk / mcpc / bds / tools（aria2 + ffmpeg + llama.cpp，合计 12 并发）** 更新，下载 → 上传 139 云盘 → 同步 R2，带 Web 界面展示最近记录。mcbe/mcpc 走 cf-worker-api + MCARC / mcappx API，无需浏览器（camoufox 仅作可选兜底）。

## 构建

本项目在 pnpm workspace 内，所有依赖用 pnpm 装：

```bash
# 1. 装依赖（workspace 根或本包）
pnpm --filter @lm0blog/mc-autosync install

# 2. 预构建：从本机凭据收集 token → config.json（构建时内联进 bundle）
pnpm --filter @lm0blog/mc-autosync prepare

# 3. 构建单文件 bundle（rolldown + inline-config plugin）
pnpm --filter @lm0blog/mc-autosync build

# 4. 把 camoufox/playwright-core 原生依赖装到 dist/native/node_modules（pnpm 隔离安装）
pnpm --filter @lm0blog/mc-autosync fetch:deps

# 5. 预置浏览器二进制到 dist/native（走 gh-proxy 镜像）
pnpm --filter @lm0blog/mc-autosync fetch:browser -- --linux    # 部署目标 Linux x64
```

产物：

```
dist/
  bundle.js         # 单文件 JS（token 已内联，无外部依赖，仅用 node:* 内置模块）
  bundle.js.map
  config.json       # 审计用副本
  native/           # 浏览器二进制 + camoufox/playwright-core 原生依赖（wasm/.node 放这里）
    node_modules/   # camoufox JS + playwright-core + 原生 .node 模块
    camoufox-linux/ # 浏览器二进制
```

把整个 `dist/` 拷到 Linux 机器，`node dist/bundle.js` 即可运行——无需再配 token。

## 运行

```bash
node dist/bundle.js              # 守护模式：Web + 每天 04:00 定时
node dist/bundle.js --once       # 立即跑一次全量同步后退出
```

Web 界面：`http://<host>:8787`，展示最近 200 条同步记录、上次运行时间，可点「立即同步」手动触发。

环境变量（覆盖内联配置）：`PORT` `SYNC_HOUR` `SYNC_MINUTE` `SOURCES` `NO_SCHEDULE=1` `HEADED=1`。

## 配置（config.json，prepare 生成）

```json
{
  "yidongAuth": "pc:账号:token",       // 139 授权串（prepare 自动从 cf-worker-api 缓存读）
  "userDomainId": "<your userDomainId>",          // 139 分享接口需要（prepare 自动从 mCloud 日志抠）
  "r2AccessKey": "<your S3 access key id>",            // S3 Access Key ID（32 位）
  "r2SecretKey": "<your S3 secret access key>",            // S3 Secret Access Key（64 位）
  "r2Endpoint": "https://<account-id>.r2.cloudflarestorage.com",
  "r2Region": "WNAM",
  "r2Bucket": "pub",
  "githubToken": "",                   // GitHub API token（可选，提配额）
  "qaiuCookie": "XLA_CI=...",          // qaiu.top 直链解析 cookie
  "apiBase": "https://a.p.z.ruanhor.dpdns.org", // cf-worker-api（sync/check、download_link）
  "mcarcBase": "https://api.mcarc.top",
  "mcappxDataUrl": "https://data.mcappx.com/v2/bedrock.json"
}
```

环境变量可覆盖：`API_BASE` `MCARC_BASE` `MCAPPX_DATA_URL`。

- **token 内联**：prepare 写 config.json，build 时 rolldown 的 `inline-config` plugin 把它替换进 bundle，运行时零配置。
- **R2（S3 协议）**：走 AWS SigV4 手写签名（`src/r2.mjs`），零第三方依赖、无 wrangler/OAuth/token 过期。长期 Access Key/Secret 由 prepare 写进 config.json 内联进 bundle。env 可覆盖：`R2_ACCESS_KEY` `R2_SECRET_KEY` `R2_ENDPOINT` `R2_REGION` `R2_BUCKET`。

## 数据源

| 源 | 上游 | 云盘目录 | R2 段 | 建分享 |
|---|---|---|---|---|
| 7zip | gh-proxy / ip7z/7zip releases（最新 3 tag） | `Public/_cdnroot/execfile/7-zip/<tag>/` | 不写 R2 | 否 |
| aria2 | gh-proxy / aria2/aria2 releases（全量 tag） | `Public/_cdnroot/execfile/aria2/<tag>/` | 不写 R2 | 否 |
| nushell（待运行） | gh-proxy / nushell/nushell releases（全量 tag） | `Public/_cdnroot/execfile/nushell/<tag>/` | 不写 R2 | 否 |
| jdk（待运行） | Adoptium Temurin 8/11/17/21/25 GitHub releases | `Public/_cdnroot/execfile/jdk/<tag>/` | 不写 R2 | 否 |
| ndk（待运行） | 官方 repository2-3.xml，最近 30 个版本、全平台 | `Public/_cdnroot/execfile/android-ndk/<版本>/` | 不写 R2 | 否 |
| ffmpeg | gh-proxy / FFmpeg-Builds releases（全部 tag） | `Public/_cdnroot/execfile/ffmpeg/<tag>/` | 不写 R2 | 否 |
| llama.cpp | gh-proxy / ggml-org/llama.cpp releases（最新 300 tag） | `Public/_cdnroot/execfile/llama.cpp/<tag>/` | 不写 R2 | 否 |
| bds | 官方 CDN（经 apiBase） | `mcbe/mcbe-bds/bin-{win,linux}[-preview]/` | `bds` | 否 |
| launcher | gh-proxy / FCL + Axolotl releases | `mcbe/fcl/<tag>/`、`mcbe/axolotl/<tag>/` | `fcl`/`axolotl`（存 file_id/size） | 否 |
| mcbe | cf-worker-api `sync/check` + MCARC（api.mcarc.top）夸克链接 | `mcbe/phone/v7a\|v8a[/beta]` | `mcbe` + `share.plugins.mcbe.phone` | 是 |
| mcpc | cf-worker-api `sync/check` + `download_link`（mcappx 上游） | `mcbe/pc/` | `mcpc` + `share.plugins.mcbe.pc` | 是 |

只有 mcbe / mcpc 会上传后创建 139 分享链接；7zip 只上传不写 R2 也不建分享，launcher 只上传 + 写 R2。

mcbe / mcpc 不再依赖浏览器：先用 `sync/check` 找出上游有包、移动云盘未镜像的版本 × 架构，再从 MCARC / `download_link` 取夸克链接，经 qaiu 解析直链。mcarc 版本组与 `share.majors` 对齐（`27.0`→`27.x`、`1.21`→`1.21.x`）。

## 浏览器（过 CF）

camoufox（反指纹 Firefox，免 key，Linux x64）。fetch-browser.mjs 从 GitHub release 经 gh-proxy 下载预置到 `dist/native/camoufox-<platform>/`。运行时 `findBinary()` 自动定位；也可用 `CAMOUFOX_BINARY_PATH` 指定。mcbe / mcpc 已走 API，不再需要浏览器（camoufox 无 aarch64/Android 构建也能跑）。

## 增量 & 安全

- 每个源独立 state（`state/data/*-state.json`），按文件尺寸 + tag 去重，断点续跑（`.part`）。
- **只下载云盘没有的**：下载前先列云盘目标目录，同尺寸已存在则跳过下载/上传（直接复用云盘 id 补 R2/state），上传成功后删除本地暂存，避免全量镜像占满磁盘。
- **退出时删缓存**：进程退出（正常结束 / `--once` / `SIGINT` / `SIGTERM`）会清空 `state/downloads` 下载缓存。
- 上传前先查云盘同尺寸文件，存在则跳过。
- **超大源连续跑（合计 12 并发：3 个源各 4）**：ffmpeg（全部 tag，约 3.9GB/tag）与 llama.cpp（最新 300 tag，约 4.5GB/tag）默认不限时，一直跑到完（`TOOLS_MAX_MINUTES` 可设正数临时限时，到点收手、state 续跑）。每个文件上传后立即删本地（传一点删一点）。
- R2 读-改-写单文件 `mcdownload.data.json`，各源只改自己那一段。
