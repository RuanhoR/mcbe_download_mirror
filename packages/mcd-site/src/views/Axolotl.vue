<script setup lang="ts">
import ReleaseAssets from '../components/ReleaseAssets.vue';
import { t } from '../i18n';
</script>

<template>
  <div class="release-page">
    <div class="page-header">
      <h1 class="page-title">{{ t('axolotl.title') }}</h1>
    </div>
    <ReleaseAssets source="axolotl" />
  </div>
</template>
