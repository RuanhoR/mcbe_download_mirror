import { createSSRApp } from 'vue';
import { createRouter, createWebHistory } from 'vue-router';
import App from './App.vue';
import './style.css';
// 页面都用静态 import，不做路由级懒加载。
// 之前每个视图各是一个 0.5~2.7KB 的独立 chunk（11 个 js），进一个页面要发 5 个请求；
// 这个站总共才一百多 KB，合成一个包更划算。
import { routes } from './routes';
import { initSeo } from './seo';
import {
  exchangeCodeForToken,
  readOAuthCallback,
  saveTokens,
  type OAuthCallback,
} from './drop-oreui/oauth';

/**
 * 客户端入口。
 *
 * 用 createSSRApp 而不是 createApp：构建时 scripts/prerender.mjs 把每个路由
 * （routes.ts 的 PRERENDER_ROUTES）预渲染成一份真实 HTML 放进 dist，
 * mount() 会在那份静态标记上做水合 —— 不跑 JS 的爬虫也能读到真实的
 * title / h1 / 正文。没有预渲染内容的路径（未知路径走 SPA 兜底）容器是空的，
 * Vue 3.5 会直接退化成全新渲染，行为不变。
 */
const router = createRouter({
	history: createWebHistory(),
	routes,
});

const app = createSSRApp(App);
// 必须先 use(router) 再 await isReady()：router 的初始导航是在 install（use）
// 时触发的，isReady() 只在这之后才可能 resolve。若反过来先等 isReady 再 use，
// 初始导航永远不被触发 —— isReady 永远 pending，mount 永不执行，整页水合不会发生
// （所有节点都是无 Vue 实例的 SSR 静态副本，弹窗的 @click 自然挂不上，表现就是「关不掉」）。
app.use(router);
initSeo(router);

async function bootstrap() {
	// OAuth 回调用同一个 SPA 兜底，不新增页面。state 校验是同步的；
	// 换 token 是网络请求，放到挂载之后，绝不堵首屏。
	let callback: OAuthCallback | undefined;
	if (window.location.pathname === '/_callback/ruanhor.dpdns.org') {
		try {
			callback = readOAuthCallback(window.location);
		} catch (error) {
			const message = error instanceof Error ? error.message : String(error);
			console.error(error);
			window.alert(`OAuth 登录失败：${message}`);
		}
		const back = callback?.returnPath?.startsWith('/') ? callback.returnPath : '/mcbe';
		await router.replace(back);
	}
	// 等路由就绪再挂载：SSR 已按当前路径渲染好首屏，客户端首帧也要渲染同一路由，
	// 否则 <main> 内容（首页卡片等）会对不上，触发水合 mismatch。
	await router.isReady();
	app.mount('#app');

	if (callback) {
		try {
			saveTokens(await exchangeCodeForToken(callback.code, callback.verifier));
		} catch (error) {
			const message = error instanceof Error ? error.message : String(error);
			console.error(error);
			window.alert(`OAuth 登录失败：${message}`);
		}
	}
}

bootstrap();
