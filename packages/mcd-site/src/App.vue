<script setup lang="ts">
import { ref, watch, onMounted } from 'vue';
import { useRoute } from 'vue-router';
import { locale, setLocale, t, initClientLocale, type Locale } from './i18n';
import TipBanner from './components/TipBanner.vue';
import Giscus from './components/Giscus.vue';

const LANGS: { value: Locale; label: string }[] = [
  { value: 'zh', label: '中文' },
  { value: 'ja', label: '日本語' },
  { value: 'en', label: 'EN' },
];

const menuOpen = ref(false);
const route = useRoute();
// 换路由收起移动端菜单
watch(() => route.path, () => (menuOpen.value = false));

// 挂载后才套用本地语言（SSR 首帧固定 zh，避免水合对不上）
onMounted(() => initClientLocale());
</script>

<template>
  <TipBanner />

  <header class="navbar">
    <div class="nav-inner">
      <RouterLink to="/" class="nav-logo">MCDownload</RouterLink>

      <button class="hamburger" :class="{ open: menuOpen }" :aria-label="t('nav.menu')" @click="menuOpen = !menuOpen">
        <span class="hamburger-line"></span>
        <span class="hamburger-line"></span>
        <span class="hamburger-line"></span>
      </button>

      <nav class="nav-links" :class="{ open: menuOpen }">
        <!-- 首页路由是前缀匹配，必须用 exact：否则在任何页面它都算 active -->
        <RouterLink to="/" active-class="" exact-active-class="active">{{ t('nav.home') }}</RouterLink>
        <RouterLink to="/mcbe" active-class="active">{{ t('nav.mcbe') }}</RouterLink>
        <RouterLink to="/mcpc" active-class="active">{{ t('nav.mcpc') }}</RouterLink>
        <RouterLink to="/bds" active-class="active">{{ t('nav.bds') }}</RouterLink>
        <!-- 社区启动器分组：桌面 hover 展开下拉，移动端菜单内平铺缩进 -->
        <div class="nav-dropdown">
          <RouterLink to="/launcher" active-class="active">
            {{ t('nav.launcher') }}
            <span class="nav-caret" aria-hidden="true"></span>
          </RouterLink>
          <div class="nav-dropdown-menu">
            <RouterLink to="/launcher/fcl" active-class="active">{{ t('nav.fcl') }}</RouterLink>
            <RouterLink to="/launcher/axolotl" active-class="active">{{ t('nav.axolotl') }}</RouterLink>
            <RouterLink to="/launcher/hmcl" active-class="active">{{ t('nav.hmcl') }}</RouterLink>
            <RouterLink to="/launcher/pcl" active-class="active">{{ t('nav.pcl') }}</RouterLink>
          </div>
        </div>
        <RouterLink to="/client" active-class="active">
          {{ t('nav.client') }}
          <span class="nav-beta">Beta</span>
        </RouterLink>
        <RouterLink to="/netease" active-class="active">{{ t('nav.netease') }}</RouterLink>
        <RouterLink to="/rank" active-class="active">{{ t('nav.rank') }}</RouterLink>
      </nav>

      <div class="lang-switch" :title="t('nav.lang')">
        <button v-for="lang in LANGS" :key="lang.value" class="chip" :class="{ active: locale === lang.value }"
          @click="setLocale(lang.value)">
          {{ lang.label }}
        </button>
      </div>
    </div>
  </header>

  <main class="main-content">
    <RouterView />
  </main>

  <!-- 全站评论区：随路由重挂(:key)以加载对应 URL 的 Giscus 对话 -->
  <Giscus :key="route.path" />

  <footer class="footer">
    <div class="footer-inner">
      <div class="footer-line">{{ t('footer.disclaimer') }}</div>
      <div class="footer-line">
        <a href="https://developers.ruanhor.dpdns.org/zh/mcdownload/guide" target="_blank" rel="noreferrer">Guide</a>
      </div>
    </div>
  </footer>
</template>
