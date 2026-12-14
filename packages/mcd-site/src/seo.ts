import { watch } from 'vue';
import type { Router } from 'vue-router';
import { locale, t, type MessageKey } from './i18n';

/** 站点常量：换域名只改这里和 index.html 里的静态标签 */
export const SITE_NAME = 'MCDownload';
export const SITE_URL = 'https://mcd.wei.qzz.io';

interface SeoDef {
	/** 完整 <title>（含站点名后缀，由 i18n 提供） */
	title: MessageKey;
	/** meta description / og:description，随语言切换 */
	desc: MessageKey;
	/** 关键词不随语言切换，中英混排 */
	keywords: string;
	/** 404 这类页面不发 canonical */
	noCanonical?: boolean;
}

/**
 * 路由 name -> SEO 定义。main.ts 里每个路由的 `meta.seo` 指向这里的 key，
 * 新增页面时两边一起加：路由 meta + 这里 + i18n 的 `seo.<key>.*` 三个键。
 */
export const SEO: Record<string, SeoDef> = {
	home: {
		title: 'seo.home.title',
		desc: 'seo.home.desc',
		keywords: 'Minecraft, MCBE, Bedrock Edition, 基岩版, 下载, APK, 启动器, FCL, PCL, HMCL, BDS',
	},
	mcbe: {
		title: 'seo.mcbe.title',
		desc: 'seo.mcbe.desc',
		keywords: 'Minecraft Bedrock Edition, MCBE APK, 基岩版 APK, Minecraft 手机版下载',
	},
	mcpc: {
		title: 'seo.mcpc.title',
		desc: 'seo.mcpc.desc',
		keywords: 'Minecraft Windows, Bedrock Windows, Appx, Minecraft Windows 版下载',
	},
	bds: {
		title: 'seo.bds.title',
		desc: 'seo.bds.desc',
		keywords: 'BDS, Bedrock Dedicated Server, Minecraft 服务端, 基岩版服务端',
	},
	fcl: {
		title: 'seo.fcl.title',
		desc: 'seo.fcl.desc',
		keywords: 'FCL, Fold Craft Launcher, Minecraft 启动器, Android 启动器',
	},
	axolotl: {
		title: 'seo.axolotl.title',
		desc: 'seo.axolotl.desc',
		keywords: 'Axolotl, Axolotl Launcher, Minecraft 启动器, Windows 启动器, macOS 启动器, Linux 启动器',
	},
	launcher: {
		title: 'seo.launcher.title',
		desc: 'seo.launcher.desc',
		keywords: 'Minecraft 启动器, Minecraft Launcher, FCL, Axolotl, HMCL, PCL, 社区启动器',
	},
	netease: {
		title: 'seo.netease.title',
		desc: 'seo.netease.desc',
		keywords: '网易版, Minecraft 中国版, 网易 Minecraft, mc.163.com',
	},
	hmcl: {
		title: 'seo.hmcl.title',
		desc: 'seo.hmcl.desc',
		keywords: 'HMCL, Hello Minecraft Launcher, Minecraft 启动器',
	},
	pcl: {
		title: 'seo.pcl.title',
		desc: 'seo.pcl.desc',
		keywords: 'PCL, Plain Craft Launcher, Minecraft 启动器, Windows 启动器',
	},
	client: {
		title: 'seo.client.title',
		desc: 'seo.client.desc',
		keywords: 'MCDownload 客户端, Minecraft 下载器, Windows 客户端, MCBE 下载工具, BDS 工具',
	},
	misc: {
		title: 'seo.misc.title',
		desc: 'seo.misc.desc',
		keywords: 'Minecraft 杂项, MCDP, Xbox Gaming Services, Microsoft Store, Minecraft 框架',
	},
	rank: {
		title: 'seo.rank.title',
		desc: 'seo.rank.desc',
		keywords: '移动云盘下载排行, 139 云盘, 外链下载排行, Minecraft 下载排行, MCDownload',
	},
	'not-found': {
		title: 'seo.notfound.title',
		desc: 'seo.notfound.desc',
		keywords: 'Minecraft, MCBE, 下载',
		noCanonical: true,
	},
};

function ensureMeta(attr: 'name' | 'property', key: string): HTMLMetaElement {
	const sel = attr === 'name' ? `meta[name="${key}"]` : `meta[property="${key}"]`;
	let el = document.head.querySelector<HTMLMetaElement>(sel);
	if (!el) {
		el = document.createElement('meta');
		el.setAttribute(attr, key);
		document.head.appendChild(el);
	}
	return el;
}

function ensureLink(rel: string): HTMLLinkElement {
	let el = document.head.querySelector<HTMLLinkElement>(`link[rel="${rel}"]`);
	if (!el) {
		el = document.createElement('link');
		el.rel = rel;
		document.head.appendChild(el);
	}
	return el;
}

const OG_LOCALE: Record<string, string> = { zh: 'zh_CN', en: 'en_US', ja: 'ja_JP' };

/** 把当前路由的标题 / 描述 / OG / canonical 写进 document（幂等，标签不存在就建） */
export function applySeo(routeName: string, path: string): void {
	const def = SEO[routeName] ?? SEO.home;
	const title = t(def.title);
	const desc = t(def.desc);
	const url = `${SITE_URL}${path === '/' ? '/' : path}`;

	document.title = title;
	ensureMeta('name', 'description').content = desc;
	ensureMeta('name', 'keywords').content = def.keywords;

	ensureMeta('property', 'og:type').content = 'website';
	ensureMeta('property', 'og:site_name').content = SITE_NAME;
	ensureMeta('property', 'og:title').content = title;
	ensureMeta('property', 'og:description').content = desc;
	ensureMeta('property', 'og:url').content = url;
	ensureMeta('property', 'og:locale').content = OG_LOCALE[locale.value] ?? 'zh_CN';

	ensureMeta('name', 'twitter:card').content = 'summary';
	ensureMeta('name', 'twitter:title').content = title;
	ensureMeta('name', 'twitter:description').content = desc;

	if (!def.noCanonical) ensureLink('canonical').href = url;
}

/**
 * 挂到路由上：切路由改一次，切语言再改一次（index.html 的静态标签只管首屏）。
 * 必须在 router.install 之前调用，初始导航的 afterEach 才不会漏。
 */
export function initSeo(router: Router): void {
	const current = () => {
		const to = router.currentRoute.value;
		const key = typeof to.meta.seo === 'string' ? to.meta.seo : typeof to.name === 'string' ? to.name : 'home';
		return { key, path: to.path };
	};
	router.afterEach((to) => {
		const key = typeof to.meta.seo === 'string' ? to.meta.seo : typeof to.name === 'string' ? to.name : 'home';
		applySeo(key, to.path);
	});
	// afterEach 注册在 router.install 之前，初始导航结束时同样会触发，不用手动补
	watch(locale, () => {
		const c = current();
		applySeo(c.key, c.path);
	});
}
