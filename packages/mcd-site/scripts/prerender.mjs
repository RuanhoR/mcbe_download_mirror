/**
 * 构建期预渲染：用 entry-server.render 把每个路由渲染成 HTML，套进以根
 * index.html 为模板的 head（验证码、资产引用等静态标签保持单一来源），
 * 在 dist 下产出每路由一份独立 HTML。不跑 JS 的爬虫也能读到真实的
 * title / h1 / 正文。
 *
 * 文件用 dist/<path>.html（/launcher/fcl -> dist/launcher/fcl.html）：
 * Workers 静态资产会把无扩展名请求解析成 <path>.html，不像目录 index
 * 那样被 auto-trailing-slash 加成带斜杠的 URL。
 */
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { PRERENDER_ROUTES, SEO, SITE_URL, render, zh } from '../dist-server/entry-server.js';

const dist = join(dirname(fileURLToPath(import.meta.url)), '..', 'dist');

/** 在已构建的 index.html 里替换某个标签的属性值（标签可能跨多行）。
 *  注意：替换值可能和原值相同（比如根路由就是首页文案），不能靠「替换前后不同」判断是否命中 */
function setAttr(html, tag, attr, attrValue, inner, replacement) {
	const re = new RegExp(`(<${tag}\\s+${attr}="${attrValue}"[\\s\\S]*?${inner}=")[^"]*(")`);
	if (!re.test(html)) throw new Error(`预渲染：模板缺 ${tag} ${attr}="${attrValue}"（${inner}）`);
	return html.replace(re, `$1${replacement}$2`);
}

const esc = (s) => s.replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

async function main() {
	const template = readFileSync(join(dist, 'index.html'), 'utf8');

	for (const { path, seo } of PRERENDER_ROUTES) {
		const def = SEO[seo];
		if (!def) throw new Error(`预渲染：路由 ${path} 没有 SEO 定义（seo=${seo}），检查 seo.ts`);
		const title = zh[def.title];
		const desc = zh[def.desc];
		const url = `${SITE_URL}${path === '/' ? '/' : path}`;

		let html = setAttr(template, 'meta', 'name', 'description', 'content', esc(desc));
		html = setAttr(html, 'meta', 'name', 'keywords', 'content', esc(def.keywords));
		html = setAttr(html, 'meta', 'property', 'og:title', 'content', esc(title));
		html = setAttr(html, 'meta', 'property', 'og:description', 'content', esc(desc));
		html = setAttr(html, 'meta', 'property', 'og:url', 'content', url);
		html = setAttr(html, 'meta', 'name', 'twitter:title', 'content', esc(title));
		html = setAttr(html, 'meta', 'name', 'twitter:description', 'content', esc(desc));
		html = setAttr(html, 'link', 'rel', 'canonical', 'href', url);
		html = html.replace(/<title>[\s\S]*?<\/title>/, `<title>${esc(title)}</title>`);

		const body = await render(path);
		if (!/<h1[\s>]/.test(body)) {
			throw new Error(`预渲染：${path} 的渲染结果里没有 <h1>，搜索引擎会报 H1 missing`);
		}
		// 注意：注入的 body 以 Vue 片段标记 <!--[--> 开头，必须紧贴 <div id="app">，
		// 中间不能有换行/空白文本节点 —— 否则 Vue 水合片段时第一个节点不是 <!--[-->，
		// 会判为 mismatch，删掉那个文本节点后把整段 fragment 重新插入，却没移除原 SSR
		// fragment，导致 #app 里出现两份完整布局（两个 main / 两个关闭按钮）。
		html = html.replace('<div id="app"></div>', `<div id="app">${body}</div>`);
		if (html.includes('<div id="app"></div>')) {
			throw new Error(`预渲染：${path} 注入正文失败（模板里没有空的 <div id="app">）`);
		}

		const rel = path === '/' ? 'index.html' : `${path.slice(1)}.html`;
		const out = join(dist, rel);
		mkdirSync(dirname(out), { recursive: true });
		writeFileSync(out, html);
		console.log(`预渲染 ${path} -> dist/${rel} (${html.length}B)`);
	}
}

main().catch((e) => {
	console.error(e);
	process.exit(1);
});
