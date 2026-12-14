<script setup lang="ts">
import { t } from '../i18n';

/**
 * 社区启动器目录页（/launcher）：本站镜像 GitHub Release 的（FCL / Axolotl）
 * 给版本列表入口，只导源站的（HMCL / PCL）给跳转入口。
 * 卡片复用首页的 .cards-grid / .home-card（全局样式）。
 */
const cards = [
	{ icon: 'FCL', titleKey: 'nav.fcl', descKey: 'launcher.cardFcl', ctaKey: 'launcher.viewList', to: '/launcher/fcl' },
	{ icon: 'Axo', titleKey: 'nav.axolotl', descKey: 'launcher.cardAxolotl', ctaKey: 'launcher.viewList', to: '/launcher/axolotl' },
	{ icon: 'HMCL', titleKey: 'nav.hmcl', descKey: 'launcher.cardHmcl', ctaKey: 'launcher.visitSite', to: '/launcher/hmcl' },
	{ icon: 'PCL', titleKey: 'nav.pcl', descKey: 'launcher.cardPcl', ctaKey: 'launcher.visitSite', to: '/launcher/pcl' },
] as const;
</script>

<template>
  <div class="launcher-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('launcher.title') }}</h1>
      <p class="page-desc">{{ t('launcher.subtitle') }}</p>
    </div>

    <div class="cards-grid">
      <RouterLink v-for="card in cards" :key="card.to" class="home-card" :to="card.to">
        <div class="card-icon">{{ card.icon }}</div>
        <div class="card-title">{{ t(card.titleKey) }}</div>
        <p class="card-desc">{{ t(card.descKey) }}</p>
        <div class="card-cta">{{ t(card.ctaKey) }} →</div>
      </RouterLink>
    </div>
  </div>
</template>
