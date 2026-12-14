/** 列表筛选 + 排序的通用逻辑（mcbe / mcpc 共用）。 */

export type SortMode = 'newest' | 'beta' | 'stable';

export interface Sortable {
	version: string;
	beta: boolean;
	date: string;
}

/**
 * 搜索匹配档位：0 = 完全相等，1 = 前缀，2 = 中缀。
 * 「搜 1.2.1」时完美匹配的 1.2.1 必须排在 1.2.13.60 这类前缀命中前面 ——
 * 单靠日期倒序的话老版本的完美匹配会沉到最后。
 */
export function matchTier(value: string, query: string): number {
	const v = value.toLowerCase();
	if (v === query) return 0;
	return v.startsWith(query) ? 1 : 2;
}

export function filterSort<T extends Sortable>(list: T[], query: string, mode: SortMode): T[] {
	const q = query.trim().toLowerCase();
	const filtered = q ? list.filter((v) => v.version.toLowerCase().includes(q)) : list.slice();
	const byMode =
		mode === 'newest'
			? (a: T, b: T) => b.date.localeCompare(a.date)
			: mode === 'beta'
				? (a: T, b: T) => Number(b.beta) - Number(a.beta) || b.date.localeCompare(a.date)
				: (a: T, b: T) => Number(a.beta) - Number(b.beta) || b.date.localeCompare(a.date);
	const sorted = filtered.slice();
	// 有搜索词时先按匹配档位（完美匹配 → 前缀 → 中缀），同档位内再按选中的排序方式
	sorted.sort((a, b) => (q ? matchTier(a.version, q) - matchTier(b.version, q) : 0) || byMode(a, b));
	return sorted;
}

/** 字节数 → 人类可读（FCL 资产用）。 */
export function formatSize(bytes: number): string {
	if (!Number.isFinite(bytes) || bytes <= 0) return '';
	if (bytes >= 1048576) return `${(bytes / 1048576).toFixed(2)}MB`;
	if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)}KB`;
	return `${bytes}B`;
}
