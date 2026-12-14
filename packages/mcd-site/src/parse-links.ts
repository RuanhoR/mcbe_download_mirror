import type { Download } from './types';

/**
 * 第三方网盘直链解析（lz.qaiu.top）。
 *
 * 夸克 / UC 没有自家开放直链接口。lz 站点的 /showList 页面列出分享内的文件，
 * 用户点哪个就解析哪个（多文件分享也适用）。解析在对方后端完成，本站只拼入口。
 */
const LZ_BASE = 'https://lz.qaiu.top/showList';

/** 这些来源代号没有自家直链接口，需要 lz 兜底解析 */
const LZ_PARSE_TYPES = new Set(['quark', 'quark-od365', 'uc']);

/** 下载项分组（VersionCard 的四个 tab） */
export type LinkGroup = 'site' | 'parse' | 'upstream' | 'hash';

/**
 * 给每个夸克 / UC 条目追加一条「解析站下载」入口，并把移动云盘排最前。
 * 解析入口写成普通 Download 项，好让它和其它条目一样进 tab、一样可复制/打开。
 */
export function withParseEntries(links: Download[]): Download[] {
	const out: Download[] = [];
	for (const link of links) {
		out.push(link);
		if (link.type && LZ_PARSE_TYPES.has(link.type) && /^https?:\/\//i.test(link.url)) {
			const pwd = link.password ? `&pwd=${encodeURIComponent(link.password)}` : '';
			out.push({
				name: `解析站下载 · ${link.name}`,
				url: `${LZ_BASE}?url=${encodeURIComponent(link.url)}${pwd}`,
				type: 'lz-parse',
			});
		}
	}
	const isMobile = (d: Download) => d.type === 'mobile-cloud';
	return [...out.filter(isMobile), ...out.filter((d) => !isMobile(d))];
}

/**
 * 把下载项分到四个 tab：
 *   site     本站下载通道（移动云盘，推荐·快速·免登录）
 *   parse    解析站下载（lz.qaiu.top）
 *   upstream 上游下载通道（OneDrive / 123 / 夸克原链 / GitHub / archive.org …）
 *   hash     原版哈希（只放 SHA-256 校验，其它 tab 不重复显示）
 */
export function groupLinks(links: Download[]): Record<LinkGroup, Download[]> {
	return {
		site: links.filter((d) => d.type === 'mobile-cloud'),
		parse: links.filter((d) => d.type === 'lz-parse'),
		upstream: links.filter((d) => d.type !== 'mobile-cloud' && d.type !== 'lz-parse'),
		hash: links.filter((d) => !!d.sha256),
	};
}
