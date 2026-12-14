<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { t } from '../i18n';
import { fetchSyncCheck } from '../api';
import type { McbeSyncReport, SyncPlatformReport } from '../types';

/**
 * 移动云盘同步进度（首页展示）。
 *
 * 数据来自 /mcdownload/sync/check?download-way=mobile-cloud —— 只统计
 * 移动云盘通道（plugin.json），123盘等别的通道不算数。服务端已排除
 * 上游 download=404 的版本，failedMajors 的组不计入分母。
 */

interface Row {
  label: string;
  synced: number;
  total: number;
  percent: number;
  unsynced: number;
  noSource: number;
  upstreamLatest: string;
  syncedLatest: string;
  done: boolean;
}

const loading = ref(true);
const error = ref('');
const rows = ref<Row[]>([]);
const updatedAt = ref('');

function toRow(label: string, report: SyncPlatformReport | null): Row | null {
  if (!report) return null;
  const total = report.syncedVersions + report.unsyncedVersions;
  if (!total) return null;
  return {
    label,
    synced: report.syncedVersions,
    total,
    percent: Math.round((report.syncedVersions / total) * 100),
    unsynced: report.unsyncedCount,
    noSource: report.noSource,
    upstreamLatest: report.upstreamLatest ? `${report.upstreamLatest.version}（${report.upstreamLatest.date}）` : '—',
    syncedLatest: report.syncedLatest ? `${report.syncedLatest.version}（${report.syncedLatest.date}）` : '—',
    done: report.unsyncedVersions === 0,
  };
}

onMounted(async () => {
  try {
    const data = await fetchSyncCheck();
    const mcbe = toRow(t('sync.mcbe'), data.mcbe as McbeSyncReport | null);
    const win = toRow(t('sync.win'), data.win);
    rows.value = [mcbe, win].filter((r): r is Row => r !== null);
    updatedAt.value = data.pluginUpdatedAt ? data.pluginUpdatedAt.slice(0, 10) : '';
  } catch (e) {
    error.value = e instanceof Error ? e.message : String(e);
  } finally {
    loading.value = false;
  }
});
</script>

<template>
  <section class="sync-progress">
    <h2 class="sync-title">{{ t('sync.title') }}</h2>
    <p class="sync-subtitle">{{ t('sync.subtitle') }}</p>

    <p v-if="loading" class="sync-state">…</p>
    <p v-else-if="error" class="sync-state sync-error">{{ error }}</p>
    <template v-else>
      <div v-for="row in rows" :key="row.label" class="sync-row">
        <div class="sync-head">
          <span class="sync-label">{{ row.label }}</span>
          <span class="sync-count" :class="{ 'sync-done': row.done }">
            {{ row.done ? t('sync.allDone') : t('sync.synced', { n: row.synced, total: row.total }) }}
          </span>
        </div>
        <div class="sync-bar">
          <div class="sync-bar-fill" :style="{ width: row.percent + '%' }"></div>
        </div>
        <div class="sync-meta">
          <span v-if="!row.done" class="sync-missing">{{ t('sync.unsynced', { n: row.unsynced }) }}</span>
          <span v-if="row.noSource">{{ t('sync.noSource', { n: row.noSource }) }}</span>
          <span>{{ t('sync.latest') }}: {{ row.upstreamLatest }}</span>
          <span>{{ t('sync.syncedLatest') }}: {{ row.syncedLatest }}</span>
        </div>
      </div>
      <p v-if="updatedAt" class="sync-updated">{{ t('sync.updatedAt') }} {{ updatedAt }}</p>
    </template>
  </section>
</template>

<style scoped>
.sync-progress {
  margin-top: 48px;
  padding: 20px 24px;
  border: 1px solid var(--border-color, rgba(128, 128, 128, 0.25));
  border-radius: 12px;
}

.sync-title {
  margin: 0;
  font-size: 18px;
}

.sync-subtitle {
  margin: 6px 0 16px;
  font-size: 13px;
  opacity: 0.7;
}

.sync-state {
  font-size: 14px;
  opacity: 0.7;
  margin: 0;
}

.sync-error {
  color: #d66;
}

.sync-row + .sync-row {
  margin-top: 18px;
}

.sync-head {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 12px;
  margin-bottom: 6px;
}

.sync-label {
  font-weight: 600;
  font-size: 14px;
}

.sync-count {
  font-size: 13px;
  opacity: 0.8;
}

.sync-done {
  color: #4caf7d;
  opacity: 1;
}

.sync-bar {
  height: 8px;
  border-radius: 4px;
  background: rgba(128, 128, 128, 0.2);
  overflow: hidden;
}

.sync-bar-fill {
  height: 100%;
  border-radius: 4px;
  background: #4caf7d;
  transition: width 0.4s ease;
}

.sync-meta {
  display: flex;
  gap: 16px;
  flex-wrap: wrap;
  margin-top: 6px;
  font-size: 12px;
  opacity: 0.65;
}

.sync-missing {
  color: #d6a24a;
  opacity: 1;
}

.sync-updated {
  margin: 14px 0 0;
  font-size: 12px;
  opacity: 0.55;
  text-align: right;
}
</style>
