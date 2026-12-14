<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue';
import { t } from '../i18n';
import { formatBytes } from '../drop-oreui/download';
import { buildNoOreUiApk, discardBuffers } from '../drop-oreui/pipeline';
import { keyFromPem, type GeneratedKey } from '../drop-oreui/signer';

/** 版本卡下载列表里的弹窗：不新增页面，处理完直接给 APK。 */
const props = withDefaults(
  defineProps<{
    version: string;
    arch: string;
    apkUrl: string;
    autoStart?: boolean;
  }>(),
  { autoStart: true },
);
const emit = defineEmits<{ close: [] }>();

const busy = ref(false);

/** 点「去 OreUI」就直接开始，弹窗只展示进度/日志/结果。 */
onMounted(() => {
  if (props.autoStart) void start();
});
const progress = ref(0);
const label = ref('');
const logs = ref<string[]>([]);
const error = ref('');
const resultUrl = ref('');
const resultName = ref('');
const resultSize = ref(0);
const privatePem = ref('');
const certPem = ref('');
let controller: AbortController | undefined;
let cleanupTimer: number | undefined;

function triggerDownload() {
  if (!resultUrl.value) return;
  const anchor = document.createElement('a');
  anchor.href = resultUrl.value;
  anchor.download = resultName.value;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
}

function cleanupAfterDownload() {
  if (cleanupTimer) window.clearTimeout(cleanupTimer);
  cleanupTimer = window.setTimeout(() => {
    void discardBuffers();
    log('已清理 IndexedDB 缓冲');
  }, 10_000);
}

onBeforeUnmount(() => {
  if (cleanupTimer) window.clearTimeout(cleanupTimer);
  if (resultUrl.value) URL.revokeObjectURL(resultUrl.value);
  void discardBuffers();
});

const customKey = computed<GeneratedKey | undefined>(() => {
  if (!privatePem.value || !certPem.value) return undefined;
  try {
    return keyFromPem(privatePem.value, certPem.value);
  } catch {
    error.value = '签名密钥 PEM 格式不正确，将使用临时密钥';
    return undefined;
  }
});

async function onKeyFile(event: Event, kind: 'private' | 'cert') {
  const file = (event.target as HTMLInputElement).files?.[0];
  if (!file) return;
  const text = await file.text();
  if (kind === 'private') privatePem.value = text;
  else certPem.value = text;
  log(`已载入自定义${kind === 'private' ? '私钥' : '证书'} PEM`);
}

function log(message: string) {
  logs.value.push(`${new Date().toLocaleTimeString('zh-CN', { hour12: false })} ${message}`);
}

function cancel() {
  controller?.abort();
  busy.value = false;
}

async function start() {
  busy.value = true;
  error.value = '';
  logs.value = [];
  progress.value = 0;
  controller = new AbortController();
  try {
    if (!props.apkUrl) throw new Error('后端没有返回移动云盘直链');
    log(`使用直链：${props.apkUrl.split('?')[0]}`);
    const result = await buildNoOreUiApk(
      {
        apkUrl: props.apkUrl,
        version: props.version,
        arch: 'v8a',
        signingKey: customKey.value,
      },
      {
        onLog: log,
        onStage: () => undefined,
        onProgress: (percent, text) => {
          progress.value = percent;
          label.value = text;
        },
      },
      controller.signal,
    );
    resultUrl.value = URL.createObjectURL(result.blob);
    resultName.value = result.filename;
    resultSize.value = result.size;
    log(`完成：${result.filename}（${formatBytes(result.size)}）`);
    triggerDownload();
    log('已触发下载，10 秒后清理缓存');
    cleanupAfterDownload();
  } catch (e) {
    error.value = e instanceof Error ? e.message : String(e);
    log(`失败：${error.value}`);
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <div class="drop-overlay" @click.self="emit('close')">
    <div class="drop-dialog" role="dialog" aria-modal="true">
      <div class="drop-head">
        <h2>{{ t('drop.title') }}</h2>
        <button class="drop-x" :aria-label="t('drop.close')" @click="emit('close')">×</button>
      </div>
      <p class="drop-meta">{{ version }} · arm64-v8a · {{ t('drop.hint') }}</p>
      <div class="drop-actions">
        <button class="drop-btn ghost" :disabled="!busy" @click="cancel">{{ t('drop.cancel') }}</button>
        <label class="drop-file">
          {{ t('drop.keyPrivate') }}
          <input type="file" accept=".pem,.key" @change="onKeyFile($event, 'private')" />
        </label>
        <label class="drop-file">
          {{ t('drop.keyCert') }}
          <input type="file" accept=".pem,.crt" @change="onKeyFile($event, 'cert')" />
        </label>
      </div>

      <p class="drop-label">{{ t('drop.keyHint') }}</p>
      <div v-if="busy || progress" class="drop-progress"><div :style="{ width: `${progress}%` }" /></div>
      <p v-if="label" class="drop-label">{{ label }}</p>
      <pre class="drop-log">{{ logs.join('\n') || t('drop.logHint') }}</pre>
      <p v-if="error" class="drop-error">{{ error }}</p>
      <a v-if="resultUrl" class="drop-btn result" :href="resultUrl" :download="resultName" @click.prevent="triggerDownload">
        {{ t('drop.result') }}：{{ resultName }}（{{ formatBytes(resultSize) }}）
      </a>
    </div>
  </div>
</template>

<style scoped>
.drop-overlay {
  position: fixed;
  inset: 0;
  z-index: 100;
  display: grid;
  place-items: center;
  padding: 16px;
  background: rgb(15 23 42 / 65%);
}
.drop-dialog {
  width: min(620px, 100%);
  max-height: 90vh;
  overflow: auto;
  padding: 20px;
  border: 1px solid var(--border);
  border-radius: 14px;
  background: var(--bg);
  color: var(--text);
  box-shadow: 0 18px 50px rgb(0 0 0 / 35%);
}
.drop-head { display: flex; align-items: center; justify-content: space-between; }
.drop-head h2 { margin: 0; font-size: 18px; color: var(--text-h); }
.drop-x { border: 0; background: none; color: var(--text-h); font-size: 26px; line-height: 1; cursor: pointer; }
.drop-meta { color: var(--text); font-size: 13px; }
.drop-actions { display: flex; gap: 10px; margin: 14px 0; }
.drop-btn {
  display: inline-block;
  border: 0;
  border-radius: 8px;
  padding: 9px 14px;
  background: var(--accent);
  color: #fff;
  font: inherit;
  font-size: 13px;
  text-decoration: none;
  cursor: pointer;
}
.drop-file {
  display: inline-flex;
  align-items: center;
  padding: 9px 12px;
  border: 1px solid var(--border);
  border-radius: 8px;
  font-size: 12px;
  color: var(--text);
  cursor: pointer;
  position: relative;
  overflow: hidden;
}
.drop-file input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
.drop-btn.ghost { background: var(--accent-bg); color: var(--text-h); border: 1px solid var(--accent-border); }
.drop-btn:disabled { opacity: .5; cursor: not-allowed; }
.drop-btn.result { background: #059669; margin-top: 12px; }
.drop-progress { height: 7px; border-radius: 99px; background: var(--border); overflow: hidden; }
.drop-progress > div { height: 100%; background: var(--accent); transition: width .2s ease; }
.drop-label { color: var(--text); font-size: 12px; }
.drop-log {
  max-height: 220px;
  overflow: auto;
  margin: 12px 0 0;
  padding: 10px;
  border-radius: 8px;
  background: #0f172a;
  color: #cbd5e1;
  font-size: 11px;
  white-space: pre-wrap;
  word-break: break-all;
}
.drop-error { color: #b91c1c; font-size: 13px; }
</style>
