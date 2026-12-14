import { createSSRApp } from 'vue';
import { renderToString } from 'vue/server-renderer';
import { createMemoryHistory, createRouter } from 'vue-router';
import App from './App.vue';
import { routes } from './routes';

/**
 * SSR 入口：只在构建期被 scripts/prerender.mjs 使用，不进浏览器 bundle。
 *
 * 把路由渲染成静态 HTML 字符串。onMounted 不会执行，所以版本列表等
 * 数据驱动的内容停在「加载中」骨架态 —— 这是有意的：数据每次进来都不一样，
 * 预渲染进 HTML 只会过期；而导航 / h1 / 描述 / 卡片 / 页脚这些结构
 * 对搜索引擎的静态抓取已经够用。
 */
export async function render(path: string): Promise<string> {
	const router = createRouter({ history: createMemoryHistory(), routes });
	router.push(path);
	await router.isReady();
	const app = createSSRApp(App);
	app.use(router);
	return renderToString(app);
}

// 预渲染脚本要用的东西统一从这里再导出（.mjs 跑不了 TS 源码）
export { PRERENDER_ROUTES } from './routes';
export { SEO, SITE_NAME, SITE_URL } from './seo';
export { zh } from './i18n/zh';
