<script setup lang="ts">
import { computed } from 'vue';
import { t, type MessageKey } from '../i18n';
import config, { yidongShareUrl } from '../config';

/**
 * 网易版 / HMCL / PCL 三个静态介绍页共用（原站就是同一模板换 class：
 * netease-page/hmcl-page/pcl-page + 对应的 <page>-card、<page>-link）。
 * 正文来自 i18n（`${page}.title` / `.desc` / `.action`），这里只管结构和 URL。
 */
const props = defineProps<{ page: string }>();

const ACTIONS: Record<string, string> = {
  netease: 'https://mc.163.com/',
  hmcl: 'https://hmcl.huangyuhui.net/',
  pcl: 'https://meloong.com/pcl',
};

const page = computed(() => (props.page in ACTIONS ? props.page : 'netease'));
const titleKey = computed(() => `${page.value}.title` as MessageKey);
const descKey = computed(() => `${page.value}.desc` as MessageKey);
const actionKey = computed(() => `${page.value}.action` as MessageKey);

/**
 * PCL 专属告示。
 *
 * 「10/20 神秘事件」= 2026-10-20 那天有人举报了某个私服，顺带把 PCL 也举报了，
 * 所以放一份作者自己在用的 2.13 备着。脱敏版里原聊天截图以占位图替代。
 *
 * 本站在站的 2.13 分享也提供解析直链，和上面的原链接并列给出。
 */
const PCL_YIDONG_URL = yidongShareUrl(config.pclFallbackShare);
/** 本站解析落地页：分享里只有一个文件（dindex 0），所以不用带 /0 */
const PCL_LOCAL_URL = `${config.parseSite}${config.parsePath}/${config.pclFallbackShare}`;
const VMWARE_URL = 'https://www.vmware.com/';
</script>

<template>
  <div :class="page + '-page'">
    <div :class="page + '-card'">
      <h1 class="page-title">{{ t(titleKey) }}</h1>
      <p class="page-desc">{{ t(descKey) }}</p>
      <a :class="page + '-link'" :href="ACTIONS[page]" target="_blank" rel="noreferrer">
        {{ t(actionKey) }}
      </a>
    </div>

    <!-- 只有 PCL 有下面这些 -->
    <section v-if="page === 'pcl'" class="pcl-notices">
      <div class="pcl-notice">
        <h2 class="notice-title">{{ t('pcl.notice1020') }}</h2>
        <p class="notice-text">{{ t('pcl.notice1020Desc') }}</p>
        <p class="notice-disclaimer">{{ t('pcl.noticeDisclaimer') }}</p>
        <ul class="notice-links">
          <li>
            <a :href="PCL_YIDONG_URL" target="_blank" rel="noreferrer">{{ t('pcl.linkYidong') }}</a>
          </li>
          <li>
            <a :href="PCL_LOCAL_URL" target="_blank" rel="noreferrer">{{ t('pcl.linkLocal') }}</a>
          </li>
          <li>
            <a :href="VMWARE_URL" target="_blank" rel="noreferrer">{{ t('pcl.linkVm') }}</a>
          </li>
        </ul>
        <div class="notice-images">
          <img src="/img/report-placeholder.svg" :alt="t('pcl.notice1020')" loading="lazy" />
          <img src="/img/report-placeholder.svg" :alt="t('pcl.notice1020')" loading="lazy" />
        </div>
      </div>

      <div class="pcl-notice">
        <h2 class="notice-title">{{ t('pcl.noticeUpdate') }}</h2>
        <p class="notice-text">{{ t('pcl.noticeUpdateDesc') }}</p>
        <pre class="notice-code">SystemSystemUpdate:3</pre>
      </div>
    </section>
  </div>
</template>

<style scoped>
/* 卡片是 480px 居中的，告示要占满整行，所以让它从 flex 容器里「掉出来」占满宽度 */
.pcl-notices {
  flex: 1 1 100%;
  width: 100%;
  margin-top: 32px;
  display: flex;
  flex-direction: column;
  gap: 18px;
}

.pcl-notice {
  padding: 22px 24px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--code-bg);
  text-align: left;
}

.notice-title {
  font-size: 17px;
  font-weight: 600;
  color: var(--text-h);
  margin: 0 0 10px;
}

.notice-text {
  font-size: 14px;
  line-height: 1.7;
  margin: 0 0 12px;
}

/* 「仅供学习参考」—— 放在下载链接正上方，让人点之前先看到 */
.notice-disclaimer {
  font-size: 13px;
  line-height: 1.6;
  margin: 0 0 12px;
  padding: 8px 12px;
  border-left: 3px solid var(--accent-border);
  background: var(--bg);
  border-radius: 0 6px 6px 0;
  color: var(--text);
}

.notice-links {
  list-style: none;
  margin: 0 0 16px;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}

.notice-links a {
  display: inline-block;
  padding: 7px 16px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: var(--bg);
  color: var(--text);
  text-decoration: none;
  font-size: 13px;
}

.notice-links a:hover {
  border-color: var(--accent-border);
  color: var(--text-h);
}

.notice-images {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
}

.notice-images img {
  max-width: 100%;
  width: 320px;
  height: auto;
  border: 1px solid var(--border);
  border-radius: 8px;
  display: block;
}

.notice-code {
  margin: 0;
  padding: 12px 16px;
  background: var(--bg);
  border: 1px solid var(--border);
  border-radius: 8px;
  font-family: var(--mono);
  font-size: 14px;
  color: var(--text-h);
  overflow-x: auto;
}

@media (max-width: 1024px) {
  .pcl-page {
    padding: 24px 16px;
  }
}
</style>
