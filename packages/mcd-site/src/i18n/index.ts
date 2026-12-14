import { ref } from 'vue';
import { zh, type MessageKey } from './zh';
import { en } from './en';
import { ja } from './ja';

export type Locale = 'zh' | 'ja' | 'en';
// StaticInfo.vue 要用 `${page}.title` 拼键再喂给 t()，所以这个类型得从这里再导出一遍
export type { MessageKey };

const messages: Record<Locale, Record<MessageKey, string>> = { zh, en, ja };
const STORAGE_KEY = 'mcd-lang';

function detect(): Locale {
	try {
		const saved = localStorage.getItem(STORAGE_KEY);
		if (saved && saved in messages) return saved as Locale;
	} catch {
		// localStorage 不可用（隐私模式等）就走下面的探测
	}
	const nav = (navigator.language || '').toLowerCase();
	if (nav.startsWith('ja')) return 'ja';
	if (nav.startsWith('en')) return 'en';
	return 'zh';
}

// SSR 与客户端首帧都固定 zh，保证预渲染 HTML 与首帧结构/文案一致；
// 真正的本地语言（localStorage / 浏览器语言）延迟到挂载后由 initClientLocale() 套用，
// 否则客户端首帧文案与 SSR 对不上，会触发水合告警甚至整段回退。
export const locale = ref<Locale>('zh');

function applyDocumentLang(l: Locale) {
	if (typeof document !== 'undefined') {
		document.documentElement.lang = l === 'zh' ? 'zh-CN' : l;
	}
}

/**
 * 客户端挂载后调用一次：套用本地语言（localStorage 或浏览器语言）。
 * 放在 onMounted 之后，避免首帧与 SSR 预渲染文案不一致。
 */
export function initClientLocale(): void {
	if (typeof window === 'undefined') return;
	locale.value = detect();
	applyDocumentLang(locale.value);
}

export function setLocale(l: Locale): void {
	locale.value = l;
	try {
		localStorage.setItem(STORAGE_KEY, l);
	} catch {
		// 存不了就只对本次生效
	}
	applyDocumentLang(l);
}

/** 渲染文案。t() 内部读 locale.value，所以切语言时模板会自动重渲染。 */
export function t(key: MessageKey, params?: Record<string, string | number>): string {
	let text: string = messages[locale.value][key] ?? zh[key] ?? key;
	if (params) {
		for (const [k, v] of Object.entries(params)) {
			text = text.split(`{${k}}`).join(String(v));
		}
	}
	return text;
}

/**
 * 下载来源标签。
 *
 * 后端返回英文代号（Download.type，如 `mobile-cloud` / `mcappx-jp`），
 * 这里按代号查 `src.*` 文案；代号不认识（老数据、上游新来源）就退回 name。
 * 这样前端再也不用拿中文名 `OneDrive`、`123云盘(原OneDrive_365)` 当 key 匹配。
 */
export function sourceLabel(item: { type?: string | undefined; name: string }): string {
	const key = item.type ? (`src.${item.type}` as MessageKey) : undefined;
	return key && key in zh ? t(key) : item.name;
}
