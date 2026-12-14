<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue';
import { useRoute } from 'vue-router';
import VersionCard from '../components/VersionCard.vue';
import { fetchMcpcDownloads, fetchMcpcList } from '../api';
import { t } from '../i18n';
import type { ListedVersion } from '../types';
import { filterSort, type SortMode } from '../utils';

/**
 * Windows 版（mcappx 源）。架构按钮照原站放在每张卡片上，
 * 只显示该版本真正有归档的架构（x64 / x86 / arm）——
 * 三路来源全空的条目 archs 是 []，卡片不渲染按钮（原来兜底伪造的
 * x64 按钮点进去必是 404）。
 */
const query = ref('');
const sort = ref<SortMode>('newest');
const versions = ref<ListedVersion[]>([]);
const loading = ref(true);
const error = ref('');
const route = useRoute();
const highlighted = ref('');
let highlightTimer: ReturnType<typeof setTimeout> | null = null;

/** 排行榜图标跳过来时：等列表加载完，滚到对应版本卡并让标题变蓝几秒 */
async function jumpToVersion() {
	const v = String(route.query.v ?? '');
	if (!v) return;
	await nextTick();
	const cards = Array.from(document.querySelectorAll<HTMLElement>('[data-version]'));
	// v2 统一格式会剥掉老版本的前导 1.：榜单给 21.x，列表里可能是 1.21.x
	const norm = (x: string) => x.replace(/^1\./, '');
	const wanted = norm(v);
	const hit = cards.find((el) => norm(el.dataset.version ?? '') === wanted)
		?? cards.find((el) => norm(el.dataset.version ?? '').startsWith(wanted))
		?? cards.find((el) => wanted.startsWith(norm(el.dataset.version ?? '\u0000')));
	if (!hit) return;
	hit.scrollIntoView({ behavior: 'smooth', block: 'center' });
	highlighted.value = hit.dataset.version ?? v;
	if (highlightTimer) clearTimeout(highlightTimer);
	highlightTimer = setTimeout(() => { highlighted.value = ''; }, 2500);
}

async function load() {
	loading.value = true;
	error.value = '';
	try {
		const list = await fetchMcpcList();
		versions.value = list.versions;
	} catch (e) {
		error.value = e instanceof Error ? e.message : t('common.loadFailed');
	} finally {
		loading.value = false;
		void jumpToVersion();
	}
}

onMounted(load);
onBeforeUnmount(() => {
	if (highlightTimer) clearTimeout(highlightTimer);
});

const shown = computed(() => filterSort(versions.value, query.value, sort.value));

const fetcherFor = (version: string) => (arch: string) => fetchMcpcDownloads(version, arch);
</script>

<template>
  <div class="mcpc-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('mcpc.title') }}</h1>
      <p class="page-count">{{ t('common.count', { n: shown.length }) }}</p>
    </div>

    <div class="toolbar">
      <input
        v-model="query"
        class="search-input"
        type="search"
        :placeholder="t('common.search')"
      />
      <select v-model="sort" class="sort-select">
        <option value="newest">{{ t('common.sortNewest') }}</option>
        <option value="beta">{{ t('common.sortBeta') }}</option>
        <option value="stable">{{ t('common.sortStable') }}</option>
      </select>
    </div>

    <div v-if="loading" class="loading-state">{{ t('common.loadingList') }}</div>
    <div v-else-if="error" class="loading-state">{{ error }}</div>
    <div v-else-if="!shown.length" class="loading-state">{{ t('common.noResults') }}</div>

    <div v-else class="versions-grid">
      <VersionCard
        v-for="item in shown"
        :key="item.version"
        :version="item.version"
        :beta="item.beta"
        :date="item.date"
        :size="item.size"
        :archs="item.archs"
        :fetcher="fetcherFor(item.version)"
        grouped
        :data-version="item.version"
        :highlight="highlighted === item.version"
      />
    </div>
  </div>
</template>
