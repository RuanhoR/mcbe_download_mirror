<script setup lang="ts">
import { t } from '../i18n';
</script>

<template>
  <div class="home">
    <section class="hero-section">
      <h1 class="hero-title">{{ t('notfound.title') }}</h1>
      <p class="hero-subtitle">{{ t('notfound.desc') }}</p>
      <RouterLink to="/" class="hero-disclaimer" style="text-decoration: none">
        {{ t('notfound.back') }}
      </RouterLink>
    </section>
  </div>
</template>
