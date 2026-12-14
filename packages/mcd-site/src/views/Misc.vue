<script setup lang="ts">
import { ref } from 'vue';
import { t, type MessageKey } from '../i18n';
import config, { yidongShareUrl } from '../config';

/**
 * 杂项文件下载。
 *
 * 这些包不在 mcappx 的常规下载列表里（框架 / MCDP / Xbox 组件 / Store 等），
 * 统一放在一个移动云盘分享里，页面只负责把「架构 -> dindex」这层映射摆出来，
 * 真正的下载走本站的解析落地页 `/a/g/download-netdist-files/:sharekey/:dindex`。
 */

/** 分享原始链接（给人核对用的） */
const YIDONG_URL = yidongShareUrl(config.miscShare);
/** 上游源站 */
const SOURCE_URL = config.miscSource;

function dlUrl(dindex: number): string {
  return `${config.parseSite}${config.parsePath}/${config.miscShare}/${dindex}`;
}

interface MiscItem {
  /** 架构标签的 i18n key */
  label: MessageKey;
  /** 在分享里的下标 */
  dindex: number;
}

interface MiscGroup {
  /** 卡片标题的 i18n key */
  title: MessageKey;
  items: MiscItem[];
}

/**
 * 架构 -> dindex 的对应关系。
 *
 * 这些数字对应分享里扁平展开后的下标（total = 12），换分享就会失效，
 * 所以以后要改这里，得先确认新的 dindex。
 */
const GROUPS: MiscGroup[] = [
  {
    title: 'misc.minecraftFramework',
    items: [
      { label: 'misc.arm', dindex: 1 },
      { label: 'misc.x86x64', dindex: 11 },
      { label: 'misc.winPhoneArm', dindex: 9 },
      { label: 'misc.winPhoneArm64', dindex: 0 },
    ],
  },
  {
    title: 'misc.mcdp',
    items: [
      { label: 'misc.arm', dindex: 4 },
      { label: 'misc.x86', dindex: 3 },
      { label: 'misc.x64', dindex: 2 },
    ],
  },
  {
    title: 'misc.xboxGamingServices',
    items: [{ label: 'misc.x86x64', dindex: 6 }],
  },
  {
    title: 'misc.microsoftStore',
    items: [{ label: 'misc.x86x64', dindex: 7 }],
  },
  {
    title: 'misc.xboxIdentityProvider',
    items: [{ label: 'misc.x86x64', dindex: 8 }],
  },
  {
    title: 'misc.gdkPatch',
    items: [{ label: 'misc.x86x64', dindex: 10 }],
  },
  {
    title: 'misc.appInstaller',
    items: [{ label: 'misc.x86x64', dindex: 5 }],
  },
];

/** 折叠卡片默认展开：这一页就这些内容，折叠起来等于页面是空的 */
const open = ref(true);
</script>

<template>
  <div class="misc-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('misc.title') }}</h1>
      <p class="misc-subtitle">{{ t('misc.subtitle') }}</p>
    </div>

    <!--
      一整张可折叠的卡片：表头是「来自 mcappx.com」，展开区在卡片内部。
      表头和展开区共用同一张卡的背景层，所以开关时卡片宽度不变。
    -->
    <div class="misc-card">
      <button class="misc-toggle" type="button" :aria-expanded="open" @click="open = !open">
        <span class="misc-toggle-label">{{ t('misc.fromMcappx') }}</span>
        <span class="misc-caret">{{ open ? '−' : '+' }}</span>
      </button>

      <div v-if="open" class="misc-body">
        <div class="misc-sources">
          <a class="misc-source" :href="YIDONG_URL" target="_blank" rel="noreferrer">
            {{ t('misc.yidongLink') }}：{{ YIDONG_URL }}
          </a>
          <a class="misc-source" :href="SOURCE_URL" target="_blank" rel="noreferrer">
            {{ t('misc.sourceSite') }}：{{ SOURCE_URL }}
          </a>
        </div>

        <div v-for="group in GROUPS" :key="group.title" class="misc-group">
          <div class="misc-group-title">{{ t(group.title) }}</div>
          <div class="misc-group-arch">
            <a
              v-for="item in group.items"
              :key="item.dindex"
              class="btn-arch"
              :href="dlUrl(item.dindex)"
              target="_blank"
              rel="noreferrer"
            >
              {{ t(item.label) }}
            </a>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
/* 容器宽度和站内其它页（.home / .mcbe-page）保持一致 */
.misc-page {
  padding: 32px 24px;
  max-width: 1126px;
  margin: 0 auto;
  width: 100%;
  box-sizing: border-box;
}

.misc-subtitle {
  font-size: 15px;
  opacity: 0.7;
  margin: 0;
}

/* 卡片本体：跟 .version-card 同一套视觉 */
.misc-card {
  background: var(--code-bg);
  border: 1px solid var(--border);
  border-radius: 12px;
  overflow: hidden;
  transition: border-color 0.2s, box-shadow 0.2s;
}

.misc-card:hover {
  border-color: var(--accent-border);
  box-shadow: var(--shadow);
}

/* 表头只是卡片的表头，背景要透出卡片的底色 */
.misc-toggle {
  display: flex;
  align-items: center;
  justify-content: space-between;
  width: 100%;
  padding: 20px;
  background: transparent;
  border: none;
  color: var(--text-h);
  font-size: 16px;
  font-weight: 600;
  font-family: inherit;
  cursor: pointer;
  text-align: left;
}

.misc-caret {
  font-size: 22px;
  line-height: 1;
  font-family: var(--mono);
  opacity: 0.6;
}

/* 展开区：单独一层背景，和表头区分开 */
.misc-body {
  padding: 20px;
  background: var(--bg);
  border-top: 1px solid var(--border);
}

.misc-sources {
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin-bottom: 20px;
  font-size: 14px;
}

.misc-source {
  word-break: break-all;
  opacity: 0.85;
}

.misc-source:hover {
  opacity: 1;
}

/* 分组卡：浮在展开区背景上，比外层卡片浅一层 */
.misc-group {
  margin-bottom: 12px;
  padding: 16px 18px;
  background: var(--code-bg);
  border: 1px solid var(--border);
  border-radius: 10px;
}

.misc-group:last-child {
  margin-bottom: 0;
}

.misc-group-title {
  font-size: 15px;
  font-weight: 600;
  color: var(--text-h);
  margin-bottom: 12px;
}

.misc-group-arch {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

/* btn-arch 是给 button 写的，套到 a 上要补上 flex 行为和文字对齐 */
.misc-group-arch .btn-arch {
  flex: 0 0 auto;
  text-decoration: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
}

@media (max-width: 1024px) {
  .misc-page {
    padding: 24px 16px;
  }
}
</style>