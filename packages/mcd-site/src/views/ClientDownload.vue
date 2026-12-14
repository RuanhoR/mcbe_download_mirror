<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { fetchClientVersionInfo, withCacheBust } from '../api';
import config from '../config';
import { t } from '../i18n';
import type { ClientVersionInfo } from '../types';
import { formatSize } from '../utils';

/**
 * 客户端下载页。
 *
 * 版本、体积、文件名和 sha256 / md5 都来自 R2 上的 mcdonload.version.info.json，
 * 由 client/scripts/version-info.mjs 在发布时生成；i18n 只兜底加载失败时的展示。
 */
type Platform = 'win' | 'android';

const platform = ref<Platform>('win');
const info = ref<ClientVersionInfo | null>(null);
const loadFailed = ref(false);
const copied = ref('');

const FEATURES = ['client.feature1', 'client.feature2', 'client.feature3'] as const;

const TABS: { key: Platform; label: string }[] = [
	{ key: 'win', label: t('client.tab.win') },
	{ key: 'android', label: t('client.tab.android') },
];

const FALLBACK_FILE: Record<Platform, string> = {
	win: 'mcdownload.client.win.exe',
	android: 'mcdownload.client.android.apk',
};

onMounted(async () => {
	try {
		info.value = await fetchClientVersionInfo();
	} catch {
		loadFailed.value = true;
	}
});

async function copyHash(kind: string, value: string) {
	if (!value) return;
	try {
		await navigator.clipboard.writeText(value);
		copied.value = kind;
	} catch {
		copied.value = '';
	}
}

const current = computed(() => {
	const p = platform.value;
	const meta = info.value?.platforms[p];
	const file = meta?.file ?? FALLBACK_FILE[p];
	return {
		file,
		url: withCacheBust(config.clientDownloadBase + file),
		platform: t(`client.platform.${p}` as never),
		size: meta ? formatSize(meta.size) || `${meta.size}B` : t(`client.size.${p}` as never),
		version: meta ? t('client.versionValue', { v: meta.version }) : t(`client.version.${p}` as never),
		download: t(`client.download.${p}` as never),
		features: FEATURES.map((key) => t(`${key}.${p}` as never)),
		note: t(`client.note.${p}` as never),
		hashes: [
			{ key: 'sha256', label: t('client.hash.sha256'), value: meta?.sha256 ?? '' },
			{ key: 'md5', label: t('client.hash.md5'), value: meta?.md5 ?? '' },
		],
	};
});
</script>

<template>
  <div class="client-page">
    <div class="page-header">
      <h1 class="page-title">
        {{ t('client.title') }}
        <span class="client-beta">{{ t('client.beta') }}</span>
      </h1>
      <p class="page-count">{{ t('client.subtitle') }}</p>
    </div>

    <div class="client-tabs" role="tablist">
      <button
        v-for="tab in TABS"
        :key="tab.key"
        type="button"
        role="tab"
        class="client-tab"
        :class="{ 'client-tab--active': platform === tab.key }"
        :aria-selected="platform === tab.key"
        @click="platform = tab.key"
      >
        {{ tab.label }}
      </button>
    </div>

    <section class="client-card">
      <div class="client-head">
        <div class="client-id">
          <div class="client-file">{{ current.file }}</div>
          <div class="client-meta">
            {{ current.platform }} · {{ current.size }} · {{ current.version }}
          </div>
        </div>
        <a class="client-btn" :href="current.url" rel="noopener">
          {{ current.download }}
        </a>
      </div>

      <div v-if="current.hashes.some((h) => h.value)" class="client-hashes">
        <div class="client-hashes-title">{{ t('client.hash.title') }}</div>
        <div v-for="h in current.hashes" :key="h.key" class="client-hash">
          <span class="client-hash-label">{{ h.label }}</span>
          <code class="client-hash-value">{{ h.value || '—' }}</code>
          <button
            type="button"
            class="client-hash-copy"
            :disabled="!h.value"
            @click="copyHash(h.key, h.value)"
          >
            {{ copied === h.key ? t('client.copied') : t('client.copy') }}
          </button>
        </div>
      </div>

      <p v-if="loadFailed" class="client-warn">{{ t('client.info.error') }}</p>

      <ul class="client-features">
        <li v-for="(feature, i) in current.features" :key="i">{{ feature }}</li>
      </ul>

      <p class="client-note">{{ current.note }}</p>
    </section>
  </div>
</template>

<style scoped>
.client-page {
  /* 与 mcbe / bds 页同款容器：居中 + 左右留白，否则内容会贴着屏幕左边 */
  padding: 32px 24px;
  max-width: 1126px;
  margin: 0 auto;
  width: 100%;
  box-sizing: border-box;
}

.client-beta {
  display: inline-block;
  margin-left: 10px;
  padding: 3px 9px;
  border: 1px solid var(--accent-border);
  border-radius: 999px;
  background: var(--accent-bg);
  color: var(--accent);
  font-size: 12px;
  font-weight: 600;
  font-family: var(--mono);
  vertical-align: middle;
}

.client-tabs {
  display: inline-flex;
  gap: 4px;
  padding: 4px;
  margin-bottom: 16px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--code-bg);
}

.client-tab {
  padding: 8px 18px;
  border: 0;
  border-radius: 9px;
  background: transparent;
  color: var(--text);
  font-size: 14px;
  font-weight: 500;
  font-family: inherit;
  cursor: pointer;
  transition: background 0.15s ease, color 0.15s ease;
}

.client-tab:hover {
  color: var(--text-h);
}

.client-tab--active {
  background: var(--accent);
  color: #fff;
  font-weight: 600;
}

.client-card {
  max-width: 760px;
  border: 1px solid var(--border);
  border-radius: 14px;
  background: var(--code-bg);
  padding: 22px 24px;
  box-shadow: var(--shadow);
}

.client-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  flex-wrap: wrap;
}

.client-file {
  font-family: var(--mono);
  font-size: 17px;
  color: var(--text-h);
}

.client-meta {
  margin-top: 6px;
  font-size: 13px;
  color: var(--text);
  font-family: var(--mono);
}

.client-btn {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 11px 20px;
  border-radius: 10px;
  background: var(--accent);
  color: #fff;
  font-weight: 600;
  text-decoration: none;
  transition: transform 0.15s ease, opacity 0.15s ease;
}

.client-btn:hover {
  transform: translateY(-1px);
  opacity: 0.92;
}

.client-hashes {
  margin-top: 20px;
  padding-top: 14px;
  border-top: 1px dashed var(--border);
}

.client-hashes-title {
  margin-bottom: 8px;
  font-size: 13px;
  font-weight: 600;
  color: var(--text-h);
}

.client-hash {
  display: flex;
  align-items: baseline;
  gap: 10px;
  padding: 5px 0;
  flex-wrap: wrap;
}

.client-hash-label {
  flex: 0 0 56px;
  font-size: 12px;
  font-family: var(--mono);
  color: var(--text);
}

.client-hash-value {
  flex: 1 1 320px;
  min-width: 0;
  font-family: var(--mono);
  font-size: 12px;
  color: var(--text-h);
  word-break: break-all;
}

.client-hash-copy {
  flex: 0 0 auto;
  padding: 3px 10px;
  border: 1px solid var(--border);
  border-radius: 7px;
  background: transparent;
  color: var(--text);
  font-size: 12px;
  font-family: inherit;
  cursor: pointer;
}

.client-hash-copy:hover:not(:disabled) {
  color: var(--accent);
  border-color: var(--accent-border);
}

.client-hash-copy:disabled {
  opacity: 0.5;
  cursor: default;
}

.client-warn {
  margin: 14px 0 0;
  padding: 8px 10px;
  border-radius: 8px;
  background: var(--code-bg);
  color: var(--text);
  font-size: 12px;
}

.client-features {
  margin: 20px 0 12px;
  padding-left: 20px;
  color: var(--text);
  font-size: 15px;
  line-height: 1.8;
}

.client-note {
  margin: 0;
  padding-top: 14px;
  border-top: 1px dashed var(--border);
  font-size: 13px;
  color: var(--text);
}
</style>
