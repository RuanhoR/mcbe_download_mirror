<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { fetchYidongRank } from '../api';
import { t } from '../i18n';
import type { YidongRank, YidongRankItem } from '../types';

/**
 * 移动云盘下载排行榜页（GET /yidong/rank）。
 *
 * 数据由 Worker Cron 每日从 139 getOutLinkList 全量同步（按 dlTimes 排序取 Top500），
 * 出站流量 = Σ 下载次数 × 按 linkID 匹配到的安装包体积，这里只读不写。
 * 文件名按 target 跳到本站 /mcbe /mcpc /pcl /misc 对应页面（带 ?v= 深链），
 * 目标页加载完会滚到版本卡并短暂高亮版本标题。
 *
 * 预渲染时 onMounted 不跑，h1 / 副标题 / 表头是静态骨架，行数据是客户端挂载后填的
 * —— 与其它数据页（Bds 等）同一套约定。
 */
const query = ref('');
const rank = ref<YidongRank | null>(null);
const loading = ref(true);
const error = ref('');

/** 表格先渲染 50 行，滚到底再自动加载下一批，最多 500 行 */
const PAGE_ROWS = 50;
const visibleCount = ref(PAGE_ROWS);
const sentinel = ref<HTMLElement | null>(null);
let observer: IntersectionObserver | null = null;

async function load() {
	loading.value = true;
	error.value = '';
	try {
		rank.value = await fetchYidongRank();
	} catch (e) {
		error.value = e instanceof Error ? e.message : t('common.loadFailed');
	} finally {
		loading.value = false;
	}
}

onMounted(() => {
	void load();
	if (typeof IntersectionObserver !== 'undefined') {
		observer = new IntersectionObserver(
			(entries) => {
				if (entries.some((e) => e.isIntersecting) && hasMore.value && !loading.value) loadMore();
			},
			{ rootMargin: '200px' },
		);
		if (sentinel.value) observer.observe(sentinel.value);
	}
});

onBeforeUnmount(() => observer?.disconnect());

const filtered = computed<YidongRankItem[]>(() => {
	const items = rank.value?.items ?? [];
	const q = query.value.trim().toLowerCase();
	return q ? items.filter((item) => item.name.toLowerCase().includes(q)) : items;
});

const shown = computed(() => filtered.value.slice(0, visibleCount.value));
const hasMore = computed(() => visibleCount.value < filtered.value.length);

function loadMore() {
	visibleCount.value = Math.min(visibleCount.value + PAGE_ROWS, filtered.value.length);
	if (observer && sentinel.value) {
		observer.unobserve(sentinel.value);
		observer.observe(sentinel.value);
	}
}

watch(query, () => {
	visibleCount.value = PAGE_ROWS;
});

watch(sentinel, (el) => {
	observer?.disconnect();
	if (el && observer) observer.observe(el);
});

/** `YYYYMMDDHHmmss` → `YYYY-MM-DD` */
function formatDate(ct: string): string {
	if (!/^\d{8}/.test(ct)) return ct;
	return `${ct.slice(0, 4)}-${ct.slice(4, 6)}-${ct.slice(6, 8)}`;
}

/** ISO 生成时间 → 本地 `YYYY-MM-DD HH:mm`（只在客户端渲染，时区随用户） */
function formatAt(iso: string): string {
	const d = new Date(iso);
	if (Number.isNaN(d.getTime())) return iso;
	const p = (n: number) => String(n).padStart(2, '0');
	return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
}

/** 文件名点击 → 本站对应下载页；带上版本键让目标页滚到那张卡 */
function targetTo(item: YidongRankItem) {
	return {
		path: item.target.page,
		query: item.target.version ? { v: item.target.version } : {},
	};
}

function formatNumber(n: number): string {
	return n.toLocaleString();
}

function formatBytes(n: number): string {
	if (!n || n < 0) return '0B';
	const units = ['B', 'KB', 'MB', 'GB', 'TB'];
	let value = n;
	let i = 0;
	while (value >= 1024 && i < units.length - 1) {
		value /= 1024;
		i++;
	}
	return `${value.toFixed(i === 0 || value >= 100 ? 0 : 1)}${units[i]}`;
}
</script>

<template>
  <div class="rank-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('rank.title') }}</h1>
      <p class="page-subtitle">{{ t('rank.subtitle') }}</p>
      <p v-if="rank" class="page-count">
        {{ t('rank.stats', { total: rank.total, dl: rank.totalDl }) }}
        · {{ t('rank.traffic', { bytes: formatBytes(rank.totalBytes) }) }}
        · {{ t('common.updatedAt') }} {{ formatAt(rank.at) }}
      </p>
    </div>

    <div class="toolbar">
      <input
        v-model="query"
        class="search-input"
        type="search"
        :placeholder="t('rank.search')"
      />
    </div>

    <div v-if="loading" class="loading-state">{{ t('common.loadingList') }}</div>
    <div v-else-if="error" class="loading-state">{{ error }}</div>
    <div v-else-if="!rank" class="loading-state">{{ t('rank.empty') }}</div>
    <div v-else-if="!shown.length" class="loading-state">{{ t('common.noResults') }}</div>

    <div v-else class="rank-table-wrap">
      <table class="rank-table">
        <thead>
          <tr>
            <th>{{ t('rank.colRank') }}</th>
            <th>{{ t('rank.colName') }}</th>
            <th class="num">{{ t('rank.colDl') }}</th>
            <th class="num">{{ t('rank.colBrw') }}</th>
            <th>{{ t('rank.colCreated') }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="item in shown" :key="item.linkID">
            <td class="rank-num">{{ item.rank }}</td>
            <td class="rank-name">
              <router-link :to="targetTo(item)">{{ item.name }}</router-link>
            </td>
            <td class="num">{{ formatNumber(item.dl) }}</td>
            <td class="num">{{ formatNumber(item.brw) }}</td>
            <td>{{ formatDate(item.ct) }}</td>
          </tr>
        </tbody>
      </table>
    </div>

    <div v-if="hasMore" ref="sentinel" class="load-area">
      <button type="button" class="load-more" @click="loadMore">
        {{ t('rank.loadMore', { shown: shown.length, total: filtered.length }) }}
      </button>
    </div>
    <p v-else-if="rank && filtered.length" class="load-end">
      {{ t('rank.allShown', { total: filtered.length }) }}
    </p>
  </div>
</template>

<style scoped>
.rank-table-wrap {
  overflow-x: auto;
}

.rank-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 14px;
}

.rank-table th,
.rank-table td {
  padding: 10px 12px;
  border-bottom: 1px solid var(--border);
  text-align: left;
  vertical-align: top;
}

.rank-table th {
  color: var(--text);
  opacity: 0.75;
  font-weight: 600;
  white-space: nowrap;
}

.rank-table .num {
  text-align: right;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.rank-num {
  font-weight: 700;
  color: var(--text);
  opacity: 0.6;
  width: 3em;
}

.rank-name a {
  color: var(--text-h);
  text-decoration: none;
  word-break: break-all;
}

.rank-name a:hover {
  color: var(--accent);
  text-decoration: underline;
}

.rank-table tbody tr:last-child td {
  border-bottom: none;
}

.load-area {
  display: flex;
  justify-content: center;
  padding: 24px 0 8px;
}

.load-more {
  padding: 8px 20px;
  border: 1px solid var(--border);
  border-radius: 6px;
  background: transparent;
  color: var(--text-h);
  font-size: 14px;
  cursor: pointer;
}

.load-more:hover {
  color: var(--accent);
  border-color: var(--accent);
}

.load-end {
  padding: 20px 0 8px;
  text-align: center;
  font-size: 13px;
  color: var(--text);
  opacity: 0.6;
}
</style>
