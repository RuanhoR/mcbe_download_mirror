<script setup lang="ts">
import { computed, ref } from 'vue';
import { locale, sourceLabel, t } from '../i18n';
import { wikiChangelogUrl } from '../config';
import type { Download } from '../types';
import { linkKind } from '../drop-oreui';
import { groupLinks, withParseEntries, type LinkGroup } from '../parse-links';

/**
 * 版本卡（mcbe / mcpc 共用，结构与原站一致）：
 *   卡片头（版本 + 测试版/正式版徽章）→ 元信息（日期/体积）→ 架构按钮（.card-arch）
 *   点架构按钮或卡片主体，在**卡片内展开**下载列表（.dl-list），没有弹窗。
 */
const props = defineProps<{
	version: string;
	beta: boolean;
	date: string;
	size?: string;
	/** 按平台分条的体积（BDS 的 Windows / Linux 各一行）；给了它就不再渲染单值 size 行 */
	sizes?: { label: string; size: string }[];
	/** 该卡片上显示的架构按钮 */
	archs: string[];
	/** 拉某个架构的下载列表 */
	fetcher: (arch: string) => Promise<Download[]>;
	/** 从排行榜深链跳过来时短时高亮版本标题 */
	highlight?: boolean;
	/** true = mcbe/mcpc 的四栏分组；false = bds 的下载/校验两栏 */
	grouped?: boolean;
}>();

const selected = ref(props.archs[0] ?? '');
const open = ref(false);
const loading = ref(false);
const error = ref('');
const links = ref<Download[]>([]);
const loadedArch = ref('');
/** 刚复制过校验值的链接 url，用来短暂显示「已复制」 */
const copiedUrl = ref('');
/** 是否展开校验指南 */
const guideOpen = ref(false);
/** 当前栏：四栏模式用 LinkGroup，两栏模式用 download/checksum */
const activeTab = ref<string>('site');

type Tab = { key: string; label: string; badge?: string };
const tabs = computed<Tab[]>(() => {
	if (props.grouped) {
		return [
			{ key: 'site', label: t('common.tabSite'), badge: t('common.siteBadge') },
			{ key: 'parse', label: t('common.tabParse') },
			{ key: 'hash', label: t('common.tabHash') },
			{ key: 'upstream', label: t('common.tabUpstream') },
		];
	}
	return [
		{ key: 'download', label: t('common.tabDownload') },
		{ key: 'checksum', label: t('common.tabChecksum') },
	];
});

/** 四栏分组结果 */
const groups = computed(() => groupLinks(links.value));

/** 当前栏要显示的条目 */
const currentLinks = computed<Download[]>(() => {
	if (props.grouped) return groups.value[activeTab.value as LinkGroup] ?? [];
	return activeTab.value === 'checksum' ? groups.value.hash : links.value;
});

/** 当前栏可见的 tab（空栏不显示）；四栏模式下解析/哈希为空时自动隐藏 */
const visibleTabs = computed(() => {
	if (!props.grouped) return tabs.value;
	return tabs.value.filter((tab) => {
		if (tab.key === 'site' || tab.key === 'upstream') return true;
		return groups.value[tab.key as LinkGroup].length > 0;
	});
});

const hasHash = computed(() => groups.value.hash.length > 0);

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

async function load(arch: string) {
	selected.value = arch;
	open.value = true;
	if (loadedArch.value === arch && links.value.length) return; // 已经拉过就不重复请求
	loading.value = true;
	error.value = '';
	links.value = [];
	try {
		const fetched = await props.fetcher(arch);
		links.value = props.grouped ? withParseEntries(fetched) : fetched;
		// 默认落在有内容的栏：四栏优先本站通道，两栏优先下载
		activeTab.value = props.grouped ? 'site' : 'download';
		if (!links.value.length) error.value = t('dialog.noOption');
		loadedArch.value = arch;
	} catch (e) {
		const message = e instanceof Error ? e.message : String(e);
		error.value =
			message.includes('no download links') || message.includes('HTTP 404')
				? t('dialog.noArch')
				: message;
		loadedArch.value = '';
	} finally {
		loading.value = false;
	}
}

function toggleMain() {
	// 没有任何可用架构（后端三路来源全空）：不发注定 404 的请求，卡片不展开
	if (!props.archs.length) return;
	if (open.value && loadedArch.value === selected.value) {
		open.value = false;
	} else {
		void load(selected.value);
	}
}

const cardClass = computed(() => ({ version: true, beta: props.beta }));

/** 旧版本一个版本可能挂多个 build，落款要保留 */
function yidongSuffix(name: string): string {
  return name.replace(/^移动云盘(?:-分享|-直链|-本站解析直链)?(?:\([^)]*\))?\s*/, '').trim();
}

/** 移动云盘两项分开标：原分享 / 本站换发的直链 */
function labelFor(link: Download): string {
  const kind = linkKind(link);
  const suffix = yidongSuffix(link.name);
  if (kind === 'share') return [t('src.mobile-cloud-share'), suffix].filter(Boolean).join(' ');
  if (kind === 'direct' && (link.type === 'mobile-cloud' || link.name.startsWith('移动云盘直链'))) {
    return [t('src.mobile-cloud-direct'), suffix].filter(Boolean).join(' ');
  }
  return sourceLabel(link);
}

/**
 * 更新日志地址（Minecraft Wiki，按当前界面语言）。
 *
 * - `version`：该版本自己的条目页 —— 这一版的完整更新日志
 * - `index`：版本记录总览页（索引）
 */
const changelog = computed(() => wikiChangelogUrl(locale.value, props.version));
</script>

<template>
  <div class="version-card" :class="cardClass">
    <div class="card-main" @click="toggleMain">
      <div class="card-header">
        <span class="version-name" :class="{ 'jump-highlight': highlight }">{{ version }}</span>
        <span class="badge" :class="beta ? 'beta-badge' : 'stable-badge'">
          {{ beta ? t('common.beta') : t('common.stable') }}
        </span>
      </div>
      <ul class="card-info">
        <li>
          <span class="info-key">{{ t('common.changelog') }}:</span>
          <a class="info-link" :href="changelog.version" target="_blank" rel="noreferrer" @click.stop>
            Minecraft Wiki
          </a>
          <a class="info-link" :href="changelog.index" target="_blank" rel="noreferrer" @click.stop>
            {{ t('common.versionIndex') }}
          </a>
        </li>
        <li v-if="date">
          <span class="info-key">{{ t('common.updatedAt') }}:</span>
          <span class="info-val">{{ date }}</span>
        </li>
        <template v-if="sizes?.length">
          <li v-for="line in sizes" :key="line.label">
            <span class="info-key">{{ line.label }}:</span>
            <span class="info-val">{{ line.size }}</span>
          </li>
        </template>
        <li v-else-if="size">
          <span class="info-key">{{ t('common.fileSize') }}:</span>
          <span class="info-val">{{ size }}</span>
        </li>
      </ul>
      <div class="card-arch">
        <template v-if="archs.length">
          <button
            v-for="arch in archs"
            :key="arch"
            class="btn-arch"
            :class="{ active: selected === arch }"
            @click.stop="load(arch)"
          >
            {{ arch }}
          </button>
        </template>
        <span v-else class="arch-none">{{ t('common.noDownloads') }}</span>
      </div>
    </div>

    <template v-if="open">
      <div v-if="loading" class="dl-status loading">{{ t('dialog.fetching') }}</div>
      <div v-else-if="error" class="dl-status error">{{ error }}</div>
      <div v-else class="dl-list">
        <div class="dl-tabs">
          <button
            v-for="tab in visibleTabs"
            :key="tab.key"
            type="button"
            class="dl-tab"
            :class="{ active: activeTab === tab.key }"
            @click.stop="activeTab = tab.key"
          >
            {{ tab.label }}
            <span v-if="tab.badge" class="dl-tab-badge">{{ tab.badge }}</span>
          </button>
        </div>

        <template v-if="activeTab === 'hash' || activeTab === 'checksum'">
          <div v-if="!hasHash" class="dl-status">{{ t('common.hashEmpty') }}</div>
          <div v-for="link in currentLinks" :key="link.url" class="dl-hash">
            <span class="dl-hash-name">{{ labelFor(link) }} sha256:</span>
            <code class="dl-hash-value">{{ link.sha256 }}</code>
            <button type="button" class="dl-hash-copy" @click.stop="copyHash(link)">
              {{ copiedUrl === link.url ? t('common.hashCopied') : t('common.hashCopy') }}
            </button>
          </div>
          <div v-if="hasHash" class="dl-guide">
            <button type="button" class="dl-guide-toggle" @click.stop="guideOpen = !guideOpen">
              {{ guideOpen ? '▾' : '▸' }} {{ t('common.hashGuideTitle') }}
            </button>
            <template v-if="guideOpen">
              <p class="dl-guide-hint">{{ t('common.hashHint') }}</p>
              <code class="dl-guide-cmd">{{ t('common.hashGuideWin') }}</code>
              <code class="dl-guide-cmd">{{ t('common.hashGuideUnix') }}</code>
            </template>
          </div>
        </template>
        <template v-else>
          <a
            v-for="link in currentLinks"
            :key="link.url"
            class="dl-item"
            :href="link.url"
            target="_blank"
            rel="noreferrer"
          >
            <span class="dl-name">{{ labelFor(link) }}</span>
            <span v-if="link.password" class="dl-pwd">{{ link.password }}</span>
            <span class="dl-arrow">→</span>
          </a>
          <div v-if="activeTab === 'parse'" class="dl-parse-by">{{ t('common.parseBy') }}</div>
        </template>
      </div>
    </template>

  </div>
</template>

<style scoped>
.version-name {
  border-radius: 4px;
  transition: color 0.6s ease, background-color 0.6s ease;
}

.version-name.jump-highlight {
  color: #2f80ff;
  background-color: rgba(47, 128, 255, 0.14);
}

.dl-tabs {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 4px 10px;
  width: 100%;
  padding: 2px 0 10px;
  box-sizing: border-box;
}

.dl-tab {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 5px;
  min-width: 0;
  padding: 5px 4px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: transparent;
  color: var(--text);
  font-size: 12px;
  font-family: inherit;
  cursor: pointer;
  transition: color 0.15s ease, border-color 0.15s ease;
}

.dl-tab:hover {
  color: var(--text-h);
}

.dl-tab.active {
  border-bottom-color: var(--accent);
  color: var(--accent);
  font-weight: 600;
}

.dl-tab-badge {
  color: var(--accent);
  font-size: 10px;
  white-space: nowrap;
}

.dl-parse-by {
  padding: 4px 10px 2px;
  font-size: 11px;
  color: var(--text);
  opacity: 0.7;
}

.dl-hash {
  display: flex;
  align-items: baseline;
  gap: 6px;
  flex-wrap: wrap;
  padding: 4px 10px;
}

.dl-hash-name {
  flex: 0 0 auto;
  font-size: 12px;
  color: var(--text);
}

.dl-hash-value {
  flex: 1 1 260px;
  min-width: 0;
  font-family: var(--mono);
  font-size: 12px;
  color: var(--text-h);
  word-break: break-all;
}

.dl-hash-copy {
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

.dl-hash-copy:hover {
  color: var(--accent);
  border-color: var(--accent-border);
}

.dl-guide {
  margin-top: 8px;
  padding: 8px 10px;
  border-radius: 8px;
  background: var(--code-bg);
}

.dl-guide-toggle {
  border: 0;
  background: transparent;
  color: var(--text-h);
  font-size: 13px;
  font-weight: 600;
  font-family: inherit;
  cursor: pointer;
  padding: 0;
}

.dl-guide-hint {
  margin: 6px 0;
  font-size: 12px;
  color: var(--text);
}

.dl-guide-cmd {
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
