<template>
  <div ref="container" class="giscus-wrap"></div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue';

/**
 * Giscus 评论区（照搬 main-page 的同款接法，配置复用同一 GitHub 仓库/分类）。
 *
 * - 配置写死指向 RuanhoR/astro_blog 仓库的 Announcements 分类；data-mapping=url
 *   让每条页面 URL 自动对应各自的讨论串，各页评论天然隔离。
 * - data-theme=preferred_color_scheme：跟随系统明暗（mcd-site 本身也是用
 *   prefers-color-scheme 做暗色，没有手动切换器，所以不用额外同步）。
 * - 只在 onMounted（客户端）注入 <script>，SSR 时容器是空的，不会破坏水合。
 * - 调用处用 :key="$route.path" 让它随路由重挂，从而加载对应 URL 的对话。
 */
const container = ref<HTMLDivElement>();

onMounted(() => {
  if (!container.value) return;
  const existing = container.value.querySelector('iframe, script[src*="giscus"]');
  if (existing) return;

  const script = document.createElement('script');
  script.src = 'https://giscus.app/client.js';
  script.setAttribute('data-repo', 'RuanhoR/astro_blog');
  script.setAttribute('data-repo-id', 'R_kgDOR6XYGw');
  script.setAttribute('data-category', 'Announcements');
  script.setAttribute('data-category-id', 'DIC_kwDOR6XYG84C79zk');
  script.setAttribute('data-mapping', 'url');
  script.setAttribute('data-strict', '0');
  script.setAttribute('data-reactions-enabled', '1');
  script.setAttribute('data-emit-metadata', '0');
  script.setAttribute('data-input-position', 'bottom');
  script.setAttribute('data-theme', 'preferred_color_scheme');
  script.setAttribute('data-lang', 'zh-CN');
  script.crossOrigin = 'anonymous';
  script.async = true;
  container.value.appendChild(script);
});
</script>

<style scoped>
.giscus-wrap {
  width: 100%;
  max-width: 1126px;
  margin: 32px auto 0;
  padding: 24px;
  box-sizing: border-box;
  border-top: 1px solid var(--border);
}
</style>
