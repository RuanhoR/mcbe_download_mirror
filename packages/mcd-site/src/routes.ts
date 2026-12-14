import type { RouteRecordRaw } from 'vue-router';
import Home from './views/Home.vue';
import Mcbe from './views/Mcbe.vue';
import Mcpc from './views/Mcpc.vue';
import Bds from './views/Bds.vue';
import LauncherIndex from './views/LauncherIndex.vue';
import Fcl from './views/Fcl.vue';
import Axolotl from './views/Axolotl.vue';
import Misc from './views/Misc.vue';
import ClientDownload from './views/ClientDownload.vue';
import Rank from './views/Rank.vue';
import StaticInfo from './views/StaticInfo.vue';
import NotFound from './views/NotFound.vue';

/**
 * 路由表：客户端入口 main.ts 和 SSR 入口 entry-server.ts 共用。
 *
 * 路由：/ /mcbe /mcpc /bds /launcher/* /netease /misc，其余 404。
 * 社区启动器收进 /launcher 多级路由（索引页 + 各启动器子页），
 * 旧址 /fcl /hmcl /pcl 客户端重定向到新址（保外链与书签）。
 *
 * meta.seo 指向 seo.ts 里的 SEO 定义 key（新页面要两边一起加），
 * initSeo 据此在每次导航 / 切语言时刷新 title、description、OG、canonical。
 */
export const routes: RouteRecordRaw[] = [
	{ path: '/', name: 'home', component: Home, meta: { seo: 'home' } },
	{ path: '/mcbe', name: 'mcbe', component: Mcbe, meta: { seo: 'mcbe' } },
	{ path: '/mcpc', name: 'mcpc', component: Mcpc, meta: { seo: 'mcpc' } },
	{ path: '/bds', name: 'bds', component: Bds, meta: { seo: 'bds' } },
	// 社区启动器（多级）
	{ path: '/launcher', name: 'launcher', component: LauncherIndex, meta: { seo: 'launcher' } },
	{ path: '/launcher/fcl', name: 'fcl', component: Fcl, meta: { seo: 'fcl' } },
	{ path: '/launcher/axolotl', name: 'axolotl', component: Axolotl, meta: { seo: 'axolotl' } },
	{
		path: '/launcher/hmcl',
		name: 'hmcl',
		component: StaticInfo,
		props: { page: 'hmcl' },
		meta: { seo: 'hmcl' },
	},
	{
		path: '/launcher/pcl',
		name: 'pcl',
		component: StaticInfo,
		props: { page: 'pcl' },
		meta: { seo: 'pcl' },
	},
	{
		path: '/netease',
		name: 'netease',
		component: StaticInfo,
		props: { page: 'netease' },
		meta: { seo: 'netease' },
	},
	// 旧址重定向（客户端 301 语义：replace）
	{ path: '/fcl', redirect: { path: '/launcher/fcl', replace: true } },
	{ path: '/hmcl', redirect: { path: '/launcher/hmcl', replace: true } },
	{ path: '/pcl', redirect: { path: '/launcher/pcl', replace: true } },
	// 杂项文件下载：只在首页有入口，不进导航栏
	{ path: '/misc', name: 'misc', component: Misc, meta: { seo: 'misc' } },
	{ path: '/client', name: 'client', component: ClientDownload, meta: { seo: 'client' } },
	// 移动云盘下载排行榜（数据来自 /yidong/rank，Cron 每日更新）
	{ path: '/rank', name: 'rank', component: Rank, meta: { seo: 'rank' } },
	{ path: '/:pathMatch(.*)*', name: 'not-found', component: NotFound, meta: { seo: 'not-found' } },
];

/**
 * 构建时要预渲染成独立 HTML 的页面（404 兜底路由不算）。
 *
 * scripts/prerender.mjs 按这里逐条生成 dist/<path>.html：不跑 JS 的爬虫
 * 也能读到该路由真实的 title / h1 / 正文。新增页面时和上面的路由一起加。
 */
export const PRERENDER_ROUTES = [
	{ path: '/', seo: 'home' },
	{ path: '/mcbe', seo: 'mcbe' },
	{ path: '/mcpc', seo: 'mcpc' },
	{ path: '/bds', seo: 'bds' },
	{ path: '/launcher', seo: 'launcher' },
	{ path: '/launcher/fcl', seo: 'fcl' },
	{ path: '/launcher/axolotl', seo: 'axolotl' },
	{ path: '/launcher/hmcl', seo: 'hmcl' },
	{ path: '/launcher/pcl', seo: 'pcl' },
	{ path: '/netease', seo: 'netease' },
	{ path: '/client', seo: 'client' },
	{ path: '/misc', seo: 'misc' },
	{ path: '/rank', seo: 'rank' },
] as const;
