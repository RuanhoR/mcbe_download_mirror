<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import VersionCard from '../components/VersionCard.vue';
import { fetchBdsDownloads, fetchBdsList } from '../api';
import { t } from '../i18n';
import type { ListedVersion } from '../types';
import { filterSort, type SortMode } from '../utils';

/**
 * BDS（Bedrock Dedicated Server）页。结构与 mcpc 相同，差别在「架构按钮」
 * 实际是平台（Windows / Linux）—— 由云盘 mcbe/mcbe-bds 下实际存在的文件决定，
 * fetcher 把按钮文案映射回后端要的 os 参数（win / linux）。
 */
const OS_OF_LABEL: Record<string, string> = { Windows: 'win', Linux: 'linux' };

const query = ref('');
const sort = ref<SortMode>('newest');
const versions = ref<ListedVersion[]>([]);
const loading = ref(true);
const error = ref('');

async function load() {
	loading.value = true;
	error.value = '';
	try {
		const list = await fetchBdsList();
		versions.value = list.versions;
	} catch (e) {
		error.value = e instanceof Error ? e.message : t('common.loadFailed');
	} finally {
		loading.value = false;
	}
}

onMounted(load);

const shown = computed(() => filterSort(versions.value, query.value, sort.value));

const fetcherFor = (version: string) => (label: string) => fetchBdsDownloads(version, OS_OF_LABEL[label] ?? label);
</script>

<template>
  <div class="bds-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('bds.title') }}</h1>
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
        :sizes="item.sizes"
        :archs="item.archs"
        :fetcher="fetcherFor(item.version)"
      />
    </div>
  </div>
</template>
