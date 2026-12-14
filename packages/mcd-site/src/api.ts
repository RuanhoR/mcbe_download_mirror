import config from './config';
import type { ClientVersionInfo, Download, ReleaseList, SyncCheck, VersionList, YidongRank } from './types';

/**
 * 所有接口都是 `{ code, data }` 信封：code === 200 才算成功。
 * **失败时 HTTP 状态也可能是 404/400，data 是错误文案** —— 所以先读 body
 * 再看状态码，否则拿不到可读的错误（会退化成光秃秃的 "HTTP 404"）。
 */
async function request<T>(path: string): Promise<T> {
	const res = await fetch(config.apiBase + path);
	let body: { code?: number; data?: T | string } | null = null;
	try {
		body = (await res.json()) as { code?: number; data?: T | string };
	} catch {
		body = null;
	}
	if (body && typeof body.code === 'number') {
		if (body.code !== 200) {
			throw new Error(typeof body.data === 'string' ? body.data : `code ${body.code}`);
		}
		return body.data as T;
	}
	if (!res.ok) throw new Error(`HTTP ${res.status}`);
	return body as T;
}

/** 一个大列表：?all=1 摊平全部组（旧的 ?major= 分组接口保留给老调用方，本站不用了） */
export function fetchMcbeList(): Promise<VersionList> {
	return request<VersionList>('/mcdownload/download/mcbe/list?all=1');
}

/**
 * type: arm64-v8a / armeabi-v7a（MCARC 手机端）或 x64（139 移动云盘的 PC 包）。
 * 注意响应形状是 data.data.downloads（信封里还套一层 data）。
 */
export async function fetchMcbeDownloads(version: string, type: string): Promise<Download[]> {
	const payload = await request<{ data?: { downloads?: Download[] } }>(
		`/mcdownload/download/mcbe/download_link?version=${encodeURIComponent(version)}&type=${encodeURIComponent(type)}`,
	);
	return payload?.data?.downloads ?? [];
}

export function fetchMcpcList(): Promise<VersionList> {
	return request<VersionList>('/mcdownload/download/mcpc/list');
}

/** arch: x64 / x86 / arm。响应同样是 data.data.downloads。 */
export async function fetchMcpcDownloads(version: string, arch: string): Promise<Download[]> {
	const payload = await request<{ data?: { downloads?: Download[] } }>(
		`/mcdownload/download/mcpc/download_link?version=${encodeURIComponent(version)}&arch=${encodeURIComponent(arch)}`,
	);
	return payload?.data?.downloads ?? [];
}

export function fetchBdsList(): Promise<VersionList> {
	return request<VersionList>('/mcdownload/download/bds/list');
}

/** os: win / linux（卡片上的架构按钮是平台名 Windows / Linux，Bds.vue 负责映射）。响应同样是 data.data.downloads。 */
export async function fetchBdsDownloads(version: string, os: string): Promise<Download[]> {
	const payload = await request<{ data?: { downloads?: Download[] } }>(
		`/mcdownload/download/bds/download_link?version=${encodeURIComponent(version)}&os=${encodeURIComponent(os)}`,
	);
	return payload?.data?.downloads ?? [];
}

export async function fetchFclList(): Promise<ReleaseList> {
	// 注意：这个接口是**裸对象**（{last_updated_at, versions, …}），
	// 没有 {code,data} 信封 —— 老 handler 就是这么返回的，别按统一信封解析。
	const res = await fetch(config.apiBase + '/mcdownload/fcl/version_list');
	if (!res.ok) throw new Error(`HTTP ${res.status}`);
	return (await res.json()) as ReleaseList;
}

/** 某个 release 资产的下载来源（移动云盘直链 + GitHub 兜底）。响应是 data.data.downloads 双层。 */
export async function fetchFclDownloads(version: string, asset: string): Promise<Download[]> {
	const payload = await request<{ data?: { downloads?: Download[] } }>(
		`/mcdownload/fcl/download_link?version=${encodeURIComponent(version)}&asset=${encodeURIComponent(asset)}`,
	);
	return payload?.data?.downloads ?? [];
}

/** Axolotl 版：接口与 fcl 同构，路径换成 /mcdownload/axolotl/*（GitHub 兜底走 gh-proxy.com） */
export async function fetchAxolotlList(): Promise<ReleaseList> {
	const res = await fetch(config.apiBase + '/mcdownload/axolotl/version_list');
	if (!res.ok) throw new Error(`HTTP ${res.status}`);
	return (await res.json()) as ReleaseList;
}

export async function fetchAxolotlDownloads(version: string, asset: string): Promise<Download[]> {
	const payload = await request<{ data?: { downloads?: Download[] } }>(
		`/mcdownload/axolotl/download_link?version=${encodeURIComponent(version)}&asset=${encodeURIComponent(asset)}`,
	);
	return payload?.data?.downloads ?? [];
}

/**
 * 移动云盘通道同步进度（win + mcbe）。
 *
 * limit=1：进度条只需要计数字段，别让服务端把几百条 unsynced 清单拖回来。
 * 服务端已排除上游 download=404 的版本。
 */
export function fetchSyncCheck(): Promise<SyncCheck> {
	return request<SyncCheck>('/mcdownload/sync/check?download-way=mobile-cloud&limit=1');
}

/** 每次请求都换一个随机 v=，绕开 R2 自定义域名的缓存，保证拿到最新产物信息。 */
export function withCacheBust(url: string): string {
	const sep = url.includes('?') ? '&' : '?';
	return `${url}${sep}v=${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

export async function fetchClientVersionInfo(): Promise<ClientVersionInfo> {
	const res = await fetch(withCacheBust(config.clientVersionUrl));
	if (!res.ok) throw new Error(`HTTP ${res.status}`);
	return (await res.json()) as ClientVersionInfo;
}

/**
 * 移动云盘下载排行榜（R2 yidong-rank.json，Cron 每日更新，60s 边缘缓存）。
 * Cron 还没生成榜单时 data 为 null —— 不是错误，页面按空态处理。
 */
export function fetchYidongRank(): Promise<YidongRank | null> {
	return request<YidongRank | null>('/yidong/rank');
}
