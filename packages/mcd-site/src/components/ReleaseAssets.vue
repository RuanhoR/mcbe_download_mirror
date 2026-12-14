<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import {
	fetchAxolotlDownloads,
	fetchAxolotlList,
	fetchFclDownloads,
	fetchFclList,
} from '../api';
import { sourceLabel, t, type MessageKey } from '../i18n';
import type { Download, Release, ReleaseAsset, ReleaseList } from '../types';
import { formatSize, matchTier } from '../utils';

/**
 * GitHub Release 资产列表（fcl / axolotl 共用）：
 * 搜索框 + 版本卡片 + 资产行点击展开来源（移动云盘直链 + GitHub）。
 * 页面标题由外层 view 给，这里只管列表本身。
 */
type Source = 'fcl' | 'axolotl';
const props = defineProps<{ source: Source }>();

const fetchList = props.source === 'fcl' ? fetchFclList : fetchAxolotlList;
const fetchDownloads = props.source === 'fcl' ? fetchFclDownloads : fetchAxolotlDownloads;

interface Row {
	release: Release;
	assets: ReleaseAsset[];
}

const rows = ref<Row[]>([]);
const query = ref('');
const loading = ref(true);
const error = ref('');

const loadingText = computed(() => t(`${props.source}.loading` as MessageKey));

/**
 * FCL 资产名带 `-all.` 的就是旧站标的「通用版」（同一版本还有
 * arm64-v8a / armeabi-v7a / x86 / x86_64 各一个包）；Axolotl 资产名自带平台，不做映射。
 */
function assetLabel(asset: ReleaseAsset): string {
	if (props.source === 'fcl' && /(^|[.-])all([.-]|$)/i.test(asset.name)) return t('fcl.universal');
	return asset.name;
}

/** 展开中的资产行：`${tag}|${asset名}` → 下载来源列表（卡片内展开，同 VersionCard） */
const openKey = ref('');
/** 展开区分两栏：下载 / 校验 */
const assetTab = ref<'download' | 'checksum'>('download');
const links = ref<Download[]>([]);
const loadingLinks = ref(false);
const linkError = ref('');
const loadedKey = ref('');
/** 刚复制过校验值的 url，用来短暂显示「已复制」 */
const copiedUrl = ref('');

async function copyHash(link: Download) {
	if (!link.sha256) return;
	try {
		await navigator.clipboard.writeText(link.sha256);
		copiedUrl.value = link.url;
		setTimeout(() => {
			if (copiedUrl.value === link.url) copiedUrl.value = '';
		}, 1500);
	} catch {
		copiedUrl.value = '';
	}
}

async function toggleAsset(release: Release, asset: ReleaseAsset) {
	const key = `${release.name}|${asset.name}`;
	if (openKey.value === key && loadedKey.value === key) {
		openKey.value = '';
		return;
	}
	openKey.value = key;
	assetTab.value = 'download';
	if (loadedKey.value === key && links.value.length) return; // 已经拉过就不重复请求
	loadingLinks.value = true;
	linkError.value = '';
	links.value = [];
	try {
		links.value = await fetchDownloads(release.name, asset.name);
		if (!links.value.length) linkError.value = t('dialog.noOption');
		loadedKey.value = key;
	} catch (e) {
		linkError.value = e instanceof Error ? e.message : t('dialog.failed');
		loadedKey.value = '';
	} finally {
		loadingLinks.value = false;
	}
}

onMounted(async () => {
	try {
		const list: ReleaseList = await fetchList();
		rows.value = list.versions.map((release) => ({
			release,
			assets: release.assets_files ?? [],
		}));
	} catch (e) {
		error.value = e instanceof Error ? e.message : t('common.loadFailed');
	} finally {
		loading.value = false;
	}
});

/** 带 sha256 的条目（校验栏只显示这些） */
const hashLinks = computed(() => links.value.filter((link) => !!link.sha256));

const shown = computed(() => {
	const q = query.value.trim().toLowerCase();
	if (!q) return rows.value;
	// 完美匹配 → 前缀 → 中缀；同档位保持接口原序（新版本在前）
	return rows.value
		.filter((r) => r.release.name.toLowerCase().includes(q))
		.map((r, i) => ({ r, i }))
		.sort((a, b) => matchTier(a.r.release.name, q) - matchTier(b.r.release.name, q) || a.i - b.i)
		.map((x) => x.r);
});
</script>

<template>
  <div class="toolbar">
    <input v-model="query" class="search-input" type="search" :placeholder="t('common.search')" />
  </div>

  <div v-if="loading" class="loading-state">{{ loadingText }}</div>
  <div v-else-if="error" class="loading-state">{{ error }}</div>
  <div v-else-if="!shown.length" class="loading-state">{{ t('common.noResults') }}</div>

  <div v-else class="releases-list">
    <div v-for="row in shown" :key="row.release.name" class="release-card">
      <div class="card-header">
        <span class="version-name">{{ row.release.name }}</span>
        <span class="version-date">{{ row.release.updated_at.slice(0, 10) }}</span>
      </div>
      <div class="assets-list">
        <template v-for="asset in row.assets" :key="asset.name">
          <button
            type="button"
            class="asset-item"
            :class="{ active: openKey === `${row.release.name}|${asset.name}` }"
            @click="toggleAsset(row.release, asset)"
          >
            <span class="asset-arch">{{ assetLabel(asset) }}</span>
            <span class="asset-size">{{ formatSize(asset.size) }}</span>
            <span class="asset-dl">{{ t('common.download') }}</span>
          </button>
          <div
            v-if="openKey === `${row.release.name}|${asset.name}`"
            class="asset-sources"
          >
			<span v-if="loadingLinks" class="asset-source-hint">{{ t('dialog.fetching') }}</span>
			<span v-else-if="linkError" class="asset-source-hint error">{{ linkError }}</span>
			<template v-else>
				<div class="asset-tabs">
					<button type="button" :class="{ active: assetTab === 'download' }" @click="assetTab = 'download'">
						{{ t('common.tabDownload') }}
					</button>
					<button type="button" :class="{ active: assetTab === 'checksum' }" @click="assetTab = 'checksum'">
						{{ t('common.tabChecksum') }}
					</button>
				</div>
				<template v-if="assetTab === 'download'">
					<a v-for="link in links" :key="link.url" class="asset-source" :href="link.url" target="_blank" rel="noreferrer">
						{{ sourceLabel(link) }}
					</a>
				</template>
				<template v-else>
					<div v-if="!hashLinks.length" class="asset-source-hint">{{ t('common.hashEmpty') }}</div>
					<div v-for="link in hashLinks" :key="link.url" class="asset-hash">
						<span class="asset-hash-name">{{ sourceLabel(link) }} sha256:</span>
						<code class="asset-hash-value">{{ link.sha256 }}</code>
						<button type="button" class="asset-hash-copy" @click.stop="copyHash(link)">
							{{ copiedUrl === link.url ? t('common.hashCopied') : t('common.hashCopy') }}
						</button>
					</div>
					<div class="asset-guide">
						<p class="asset-guide-hint">{{ t('common.hashHint') }}</p>
						<code class="asset-guide-cmd">{{ t('common.hashGuideWin') }}</code>
						<code class="asset-guide-cmd">{{ t('common.hashGuideUnix') }}</code>
					</div>
				</template>
			</template>
          </div>
        </template>
      </div>
    </div>
  </div>
</template>

<style scoped>
.asset-tabs {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 4px 10px;
  width: 100%;
  padding: 2px 0 8px;
  box-sizing: border-box;
}

.asset-tabs button {
  padding: 5px 4px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: transparent;
  color: var(--text);
  font-size: 12px;
  font-family: inherit;
  cursor: pointer;
}

.asset-tabs button.active {
  border-bottom-color: var(--accent);
  color: var(--accent);
  font-weight: 600;
}

.asset-hash {
  display: flex;
  align-items: baseline;
  gap: 6px;
  flex-wrap: wrap;
  padding: 4px 0;
}

.asset-hash-name {
  flex: 0 0 auto;
  font-size: 12px;
  color: var(--text);
}

.asset-hash-value {
  flex: 1 1 260px;
  min-width: 0;
  font-family: var(--mono);
  font-size: 12px;
  color: var(--text-h);
  word-break: break-all;
}

.asset-hash-copy {
  flex: 0 0 auto;
  padding: 2px 10px;
  border: 1px solid var(--border);
  border-radius: 7px;
  background: transparent;
  color: var(--text);
  font-size: 12px;
  font-family: inherit;
  cursor: pointer;
}

.asset-hash-copy:hover {
  color: var(--accent);
  border-color: var(--accent-border);
}

.asset-guide {
  padding: 8px 10px;
  border-radius: 8px;
  background: var(--code-bg);
}

.asset-guide-hint {
  margin: 0 0 6px;
  font-size: 12px;
  color: var(--text);
}

.asset-guide-cmd {
  display: block;
  margin-top: 5px;
  padding: 6px 8px;
  border-radius: 6px;
  background: var(--border);
  color: var(--text-h);
  font-family: var(--mono);
  font-size: 12px;
  word-break: break-all;
}
</style>
