/** 后端 API 基址（lm0blog 的 cf-worker-api）。 */

/**
 * Minecraft Wiki 的「携带版」命名范围。
 *
 * 1.2（独乐不如众乐更新）起游戏才改叫基岩版，更早的版本页都挂在
 * 携带版（Pocket Edition）名下 —— 用 `基岩版0.1.1` / `Bedrock_Edition_0.1.1`
 * 这类地址会 404。2026-11 用各语言 wiki 的 api.php 逐版本核实过：
 *   - zh：`携带版0.1.0` ～ `携带版1.1.x` 都存在（不带 v/alpha 后缀）
 *   - en/ja：0.x 段是 `Pocket Edition vX.Y.Z alpha`，1.0/1.1 段是
 *     `Pocket Edition X.Y.Z`（ja 的 1.0.x 会重定向到 `Pocket Edition 1.0`）
 *   - ko：没有任何按版本的条目页（见 config.wiki.ko）
 */
function pocketEra(version: string): boolean {
	const m = /^(\d+)\.(\d+)/.exec(version);
	if (!m) return false;
	const major = Number(m[1]);
	const minor = Number(m[2]);
	return major === 0 || (major === 1 && minor <= 1);
}

function pocketWikiUrl(lang: 'en' | 'ja', version: string): string {
	const base = lang === 'en' ? 'https://minecraft.wiki/w/' : `https://${lang}.minecraft.wiki/w/`;
	const v = version.replace(/\.b\d+$/i, ''); // 0.16.0.b5 这类 build 号没有独立条目，落到 0.16.0
	const title = v.startsWith('0.') ? `Pocket_Edition_v${v}_alpha` : `Pocket_Edition_${v}`;
	return `${base}${title}`;
}

const config = {
	apiBase: 'https://a.p.z.ruanhor.dpdns.org',

	/** 客户端版本信息（R2 pub 桶根目录，公开域名直读） */
	clientVersionUrl: 'https://file-s3.wei.qzz.io/mcdonload.version.info.json',
	clientDownloadBase: 'https://file-s3.wei.qzz.io/',

	/**
	 * 移动云盘解析落地页（main-page 提供的子服务）。
	 *
	 * 路径段放 139 的 linkID，可选的 dindex 不写就是第一个文件。
	 * 落地页那边 `readTarget()` 认裸 linkID，提取码走 `?code=`。
	 */
	parseSite: 'https://ruanhor.dpdns.org',
	parsePath: '/a/g/download-netdist-files',

	/** 139 分享链接的格式（分享页的 hash 路由） */
	yidongShareBase: 'https://yun.139.com/shareweb/#/w/i/',

	/**
	 * 移动云盘通道总链接（页脚数据源里列的那个）。
	 *
	 * 这是个长期存在的分享，所有 mcbe/mcpc 的移动云盘条目都从它派生。
	 */
	yidongChannelShare: '2ygb60euqBmy7',

	/**
	 * 杂项安装包所在的移动云盘分享。
	 *
	 * 页面按「架构 -> dindex」映射给出下载按钮，dindex 对应分享里
	 * 扁平展开后的下标（total = 12）。换分享就要重新对一遍 dindex。
	 */
	miscShare: '2yrhRLqd3yrif',

	/** 杂项安装包的上游源站 */
	miscSource: 'https://www.mcappx.com/download/',

	/**
	 * PCL 备用的 2.13 版本（作者自己在用的那份）。
	 *
	 * 起因是 2026-10-20 那次「私服被举报、顺带把 PCL 也举报了」的事件，
	 * 所以放一份旧版备着。分享里只有一个文件，dindex 就是 0。
	 */
	pclFallbackShare: '2yrhNScrKxFwt',

	/**
	 * Minecraft Wiki 的「基岩版版本记录」页，按语言给不同地址。
	 *
	 * 命名规则（wiki 把各语言的标题都改过一轮，别用旧标题）：
	 *   - zh：`基岩版<版本号>`，例如 https://zh.minecraft.wiki/w/基岩版26.70.21
	 *   - en/ja：`Bedrock_Edition_<版本号>`，英文版在根域 minecraft.wiki
	 *   - ko：没有按版本的条目页，版本链接只能退回它的版本记录索引页
	 *
	 * 每种语言两个地址：某个版本自己的条目页（该版本的完整更新日志），
	 * 以及版本记录总览页（索引）。
	 */
	wiki: {
		zh: {
			version: (v: string) => {
				const base = v.replace(/\.b\d+$/i, ''); // build 号后缀同上，落到基础版本条目
				const era = pocketEra(v) ? '携带版' : '基岩版';
				return `https://zh.minecraft.wiki/w/${encodeURIComponent(`${era}${base}`)}`;
			},
			index: `https://zh.minecraft.wiki/w/${encodeURIComponent('基岩版版本记录')}`,
		},
		en: {
			version: (v: string) => (pocketEra(v) ? pocketWikiUrl('en', v) : `https://minecraft.wiki/w/Bedrock_Edition_${v}`),
			index: 'https://minecraft.wiki/w/Bedrock_Edition_version_history',
		},
		ja: {
			version: (v: string) => (pocketEra(v) ? pocketWikiUrl('ja', v) : `https://ja.minecraft.wiki/w/Bedrock_Edition_${v}`),
			index: `https://ja.minecraft.wiki/w/${encodeURIComponent('更新履歴/Bedrock_Edition')}`,
		},
		ko: {
			// ko wiki 没有按版本的条目页（携带版/基岩版都查过，只有索引），
			// 版本链接退回索引页，别给用户 404
			version: () => `https://ko.minecraft.wiki/w/${encodeURIComponent('Bedrock_Edition_버전_역사')}`,
			index: `https://ko.minecraft.wiki/w/${encodeURIComponent('Bedrock_Edition_버전_역사')}`,
		},
	},
} as const;

/**
 * 某个版本在 wiki 上的两个地址。
 *
 * - `version`：该版本自己的条目页（这才是「这一版的更新日志」）
 * - `index`：版本记录总览页（索引）
 */
export function wikiChangelogUrl(locale: string, version: string): {
	version: string;
	index: string;
} {
	const lang = (locale in config.wiki ? locale : 'en') as keyof typeof config.wiki;
	const w = config.wiki[lang];
	return { version: w.version(version), index: w.index };
}

/** 139 分享页的完整链接 */
export function yidongShareUrl(linkID: string): string {
	return `${config.yidongShareBase}${linkID}`;
}

export default config;
