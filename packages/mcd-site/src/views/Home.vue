<script setup lang="ts">
import { t } from '../i18n';
import config, { yidongShareUrl } from '../config';
import Notification from './Notification.vue';
import SyncProgress from '../components/SyncProgress.vue';

/**
 * 首页入口卡（原版结构：icon + 标题 + 描述 + CTA，整卡可点）。
 *
 * 顺序和导航栏一致：MCBE / MCPC / BDS / 启动器（→ /launcher 目录页）/ 网易 / 下载排行。
 * 启动器整类收进 /launcher/*，首页只放一张目录卡；
 * 「杂项文件下载」反过来：只在首页有卡片，**不**进导航栏。
 */
const cards = [
  { icon: 'MC', titleKey: 'nav.mcbe', descKey: 'home.cardMcbe', ctaKey: 'home.browseVersions', to: '/mcbe' },
  { icon: 'Win', titleKey: 'nav.mcpc', descKey: 'home.cardWin', ctaKey: 'home.browseWindows', to: '/mcpc' },
  { icon: 'BDS', titleKey: 'nav.bds', descKey: 'home.cardBds', ctaKey: 'home.browseVersions', to: '/bds' },
  { icon: 'Lch', titleKey: 'nav.launcher', descKey: 'home.cardLaunchers', ctaKey: 'home.browseLaunchers', to: '/launcher' },
  { icon: 'Net', titleKey: 'nav.netease', descKey: 'home.cardNetease', ctaKey: 'home.visitWebsite', to: '/netease' },
  { icon: 'Rank', titleKey: 'nav.rank', descKey: 'home.cardRank', ctaKey: 'home.viewRank', to: '/rank' },
  { icon: 'Misc', titleKey: 'misc.title', descKey: 'home.cardMisc', ctaKey: 'home.viewDownloads', to: '/misc' },
] as const;

/**
 * 页脚的数据源出处。
 *
 * 这站所有直链都是从这三处收集来的，列出来是为了让人能自己去核对，
 * 也方便数据源改版时知道该去哪里看。
 */
const sources = [
  { label: 'mcappx.com', url: 'https://www.mcappx.com/' },
  { label: 'bbk.endyun.ltd', url: 'https://bbk.endyun.ltd/' },
  {
    labelKey: 'footer.sourceYidong',
    url: yidongShareUrl(config.yidongChannelShare),
  },
] as const;
</script>

<template>
  <Notification></Notification>
  <div class="home">
    <section class="hero-section">
      <h1 class="hero-title">{{ t('home.title') }}</h1>
      <p class="hero-subtitle">{{ t('home.subtitle') }}</p>
      <span class="hero-disclaimer">{{ t('home.disclaimer') }}</span>
    </section>

    <div class="cards-grid">
      <RouterLink v-for="card in cards" :key="card.to" class="home-card" :to="card.to">
        <div class="card-icon">{{ card.icon }}</div>
        <div class="card-title">{{ t(card.titleKey) }}</div>
        <p class="card-desc">{{ t(card.descKey) }}</p>
        <div class="card-cta">{{ t(card.ctaKey) }} →</div>
      </RouterLink>
    </div>

    <SyncProgress></SyncProgress>

    <footer class="home-footer">
      <p class="footer-label">{{ t('footer.sources') }}</p>
      <ul class="footer-sources">
        <li v-for="s in sources" :key="s.url">
          <a :href="s.url" target="_blank" rel="noreferrer">{{ 'labelKey' in s ? t(s.labelKey) : s.label }}</a>
        </li>
      </ul>
    </footer>
  </div>
</template>

<style scoped>
.home-footer {
  margin-top: 48px;
  padding-top: 20px;
  border-top: 1px solid var(--border-color, rgba(128, 128, 128, 0.25));
  text-align: center;
}

.footer-label {
  font-size: 12px;
  opacity: 0.6;
  margin: 0 0 8px;
}

.footer-sources {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  gap: 18px;
  justify-content: center;
  flex-wrap: wrap;
  font-size: 13px;
}

.footer-sources a {
  opacity: 0.8;
  word-break: break-all;
}

.footer-sources a:hover {
  opacity: 1;
  text-decoration: underline;
}
</style>
