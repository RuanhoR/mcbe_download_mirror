# mcbe_download_mirror

Minecraft 基岩版 / 启动器下载镜像的开源实现，由两个部分组成：

| 目录 | 说明 |
| --- | --- |
| `packages/mcd-site` | 下载站前端（Vue 3 + Vite），部署为 Cloudflare Worker 静态站点。数据来自 lm0blog 的 `/mcdownload` API。 |
| `packages/mc-autosync` | Linux 定时同步器：检查 7zip / launcher / mcbe / mcpc / bds / tools 更新，上传 139 云盘、同步 R2，带 Web 记录界面。 |

> 这是脱敏后的镜像版本。源码结构、构建流程与原项目一致，但**所有真实凭据（139 授权串 / 账号 ID、R2 token 与 S3 密钥、cookie、GitHub token、OAuth client ID、设备 ID、邮箱等）均已替换为占位符**。要真正跑起来，需按下面的说明填自己的配置。

## 目录结构

```
.
├── packages/
│   ├── mcd-site/        # 下载站
│   └── mc-autosync/     # 定时同步器
├── pnpm-workspace.yaml  # 统一版本 catalog
├── tsconfig.base.json
└── LICENSE              # Apache-2.0
```

## 快速开始

需要 Node.js >= 22.15 与 pnpm 11（workspace 根只装一次）：

```bash
pnpm install
```

### 下载站

```bash
pnpm dev            # 本地开发
pnpm build          # 类型检查 + 构建 + SSR 预渲染
```

部署用 `packages/mcd-site/wrangler.jsonc`，域名、worker 名按自己的账号改。前端 API 基址等地址在 `packages/mcd-site/src/config.ts`，139 分享 ID、OAuth client ID 等需换成你自己的。

### 同步器

```bash
cp packages/mc-autosync/config.example.json packages/mc-autosync/config.json
# 编辑 config.json，填入你自己的凭据；也可用环境变量覆盖（见 README）
pnpm build:autosync
node packages/mc-autosync/dist/bundle.js --once
```

`config.json` 已被 gitignore，密钥只进构建产物、不进仓库。详细的数据源、环境变量与运行方式见 `packages/mc-autosync/README.md`。

## 凭据填写清单

- `config.example.json` 里的每一项都是占位符，必须替换。
- `packages/mc-autosync/src/config.mjs` 与 `scripts/prepare.mjs` 的默认值为空，请通过环境变量或 `config.json` 提供。
- `packages/mcd-site/src/drop-oreui/oauth.ts` 的 `OAUTH_CLIENT_ID` 需换成你注册的 OAuth 应用。
- `packages/mcd-site/src/components/Giscus.vue` 的评论仓库 ID、站点域名、Bing 验证 meta 等面向公众的站点配置，按自己的站点修改。
- `src/drop-oreui/default-key.ts` 是**公开测试用的自签名密钥**（源码注释已说明），不是保密凭据；生产环境建议自行生成。

## 许可

[Apache-2.0](./LICENSE)。注意本仓库包含逆向分析得到的 139 云盘客户端代码（`packages/mc-autosync/src/vendor/`），使用前请自行评估相关服务条款。
