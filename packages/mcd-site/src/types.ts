/** 大列表条目（mcbe / mcpc 共用） */
export interface ListedVersion {
	version: string;
	beta: boolean;
	date: string;
	size: string;
	/**
	 * 按平台分条的体积（BDS：Windows / Linux 各一行，服务端格式化好的字符串）。
	 * 有它时忽略单值 `size`（BDS 两个平台没有单值语义，size 恒为空串）。
	 */
	sizes?: { label: string; size: string }[];
	/**
	 * 该版本实际可用的架构（mcbe: arm64-v8a / armeabi-v7a；mcpc: x64 / x86 / arm），
	 * 与后端 download_link 的来源并集一致。空数组 = 无可用下载，卡片不渲染架构按钮。
	 */
	archs: string[];
}

/** GET /mcdownload/download/mcbe/list?all=1 和 /mcpc/list 的 data（同一个大列表形状） */
export interface VersionList {
	total: number;
	versions: ListedVersion[];
}

export interface Download {
	name: string;
	url: string;
	password?: string;
	/**
	 * 来源的英文代号（`mobile-cloud` / `mcappx-jp` / `pan123` …）。
	 * 文案走 i18n 的 `src.<代号>` 映射，name 只是认不出代号时的兜底。
	 */
	type?: string;
	/**
	 * 整文件哈希（小写 hex），仅移动云盘通道条目可能带。
	 * 139 的 `/file/list` 直接返回 contentHash（sha256），后端换直链时顺手带上。
	 */
	sha256?: string;
}

/** download_link 接口里 data.data 的形状 */
export interface DownloadResult {
	downloads: Download[];
	/** mcpc 会带 mcappx 页面 HTML，前端用不到 */
	mcappxResponse?: string;
}

/** GitHub releases 列表（fcl / axolotl version_list 共用同一形状） */
export interface ReleaseAsset {
	name: string;
	size: number;
	content_type: string;
	download_url: string;
}

export interface Release {
	name: string;
	github_url: string;
	created_at: string;
	updated_at: string;
	assets_files: ReleaseAsset[];
}

export interface ReleaseList {
	last_updated_at: string;
	create_at: string;
	'data_re-fetch_at': string;
	versions: Release[];
}

/* ================= 移动云盘同步进度（GET /mcdownload/sync/check） ================= */

/** 一条「未同步」任务，粒度：版本 × 架构 */
export interface SyncUnsyncedEntry {
	version: string;
	date: string;
	beta: boolean;
	arch: string;
	/** mc 流水线的云盘目录 */
	folder: string;
}

/** 单平台同步报告 */
export interface SyncPlatformReport {
	upstreamLatest: { version: string; date: string; archs: string[] } | null;
	/** 最近一个全镜像的版本 */
	syncedLatest: { version: string; date: string } | null;
	hasUpdate: boolean;
	/** 上游至少有一个可用包的版本数 */
	considered: number;
	/** 上游一个包都没有而被排除的版本数 */
	noSource: number;
	/** 未同步的「版本 × 架构」条数 */
	unsyncedCount: number;
	/** 全镜像的版本数（进度条分母的另一部分） */
	syncedVersions: number;
	/** 缺至少一个架构的版本数 */
	unsyncedVersions: number;
	/** 请求带 limit 时是截断后的清单，进度看 unsyncedVersions */
	unsynced: SyncUnsyncedEntry[];
}

export interface McbeSyncReport extends SyncPlatformReport {
	latestMajor: string | null;
	queriedMajors: string[];
	/** 上游拉取失败的版本组，这些组没被计入 */
	failedMajors: string[];
}

/** GET /mcdownload/sync/check 的 data */
export interface SyncCheck {
	generatedAt: string;
	/** R2 单文件 share 段（mcdownload.data.json）的写入时间，镜像数据的裁判时钟 */
	pluginUpdatedAt: string | null;
	/** 传了 download-way=mobile-cloud 时回显 */
	downloadWay: string | null;
	win: SyncPlatformReport | null;
	mcbe: McbeSyncReport | null;
}

/* ================= 客户端版本信息（R2 mcdonload.version.info.json） ================= */

export interface ClientPlatformInfo {
	version: string;
	file: string;
	size: number;
	sha256: string;
	md5: string;
}

export interface ClientVersionInfo {
	schema: number;
	updatedAt: string;
	platforms: Record<'win' | 'android', ClientPlatformInfo>;
}

/* ================= 下载排行榜（GET /yidong/rank） ================= */

/** 榜单条目点开后要去的页面与版本键 */
export interface YidongRankTarget {
	page: string;
	version: string;
}

/** 榜单单条 */
export interface YidongRankItem {
	rank: number;
	linkID: string;
	name: string;
	/** 累计下载次数 */
	dl: number;
	/** 累计浏览次数 */
	brw: number;
	/** 分享对应安装包体积（字节，匹配不到为 0） */
	bytes: number;
	/** 点击图标后跳转的目标页面与版本 */
	target: YidongRankTarget;
	/** 创建时间 `YYYYMMDDHHmmss`（东八区） */
	ct: string;
	suffix: string;
	/** 提取码；分享带密码时才有，拼解析落地页用 */
	passwd?: string;
}

/** GET /yidong/rank 的 data（Cron 还没生成榜单时为 null） */
export interface YidongRank {
	v: number;
	/** 生成时间（ISO） */
	at: string;
	/** 上榜分享数（已剔除无对应页面的） */
	total: number;
	/** 139 账号下分享总数（含被剔除的） */
	sourceTotal: number;
	/** 全部有效分享的下载次数之和 */
	totalDl: number;
	/** 累计出站流量（字节） */
	totalBytes: number;
	items: YidongRankItem[];
}
