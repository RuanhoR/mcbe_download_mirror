<script setup lang="ts">
import { ref, onMounted } from 'vue';
import { t } from '../i18n';

/**
 * 顶部一次性提示条。
 *
 * 关掉就记住：写 localStorage，刷新、换路由、重开标签页都不再出现。
 * 存的是「已经看过」而不是「已关闭」—— 因为从没显示过的人不该被永久标记。
 *
 * SSR 安全：visible 初始固定为 true（与 SSR 预渲染一致），「是否已关闭」
 * 延迟到 onMounted 再从 localStorage 读。否则客户端首帧会因 localStorage
 * 状态不同而少渲染这个 div，导致根节点结构对不上、整段水合回退、
 * SSR 副本残留成两份布局（两个 <main>）。
 */
const STORAGE_KEY = 'mcd.tip.dismissed';

const visible = ref(true);

function readDismissed(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) === '1';
  } catch {
    // 隐私模式下 localStorage 会抛，提示就当没关过，每次都显示
    return false;
  }
}

onMounted(() => {
  if (readDismissed()) visible.value = false;
});

function dismiss() {
  visible.value = false;
  try {
    localStorage.setItem(STORAGE_KEY, '1');
  } catch {
    // 存不进去就算了，这次会话里不再显示
  }
}
</script>

<template>
  <div v-if="visible" class="tip-banner" role="status">
    <span class="tip-text">{{ t('tip.banner') }}</span>
    <button class="tip-close" type="button" :aria-label="t('tip.dismiss')" @click="dismiss">×</button>
  </div>
</template>

<style scoped>
.tip-banner {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 8px 16px;
  background: var(--tip-bg, rgba(255, 193, 7, 0.14));
  border-bottom: 1px solid var(--tip-border, rgba(255, 193, 7, 0.35));
  font-size: 13px;
  line-height: 1.5;
}

/* 顶部悬浮：往下滑也还看得见，别让它挡住内容 */
.tip-banner {
  position: sticky;
  top: 0;
  z-index: 20;
}

.tip-text {
  flex: 1;
  min-width: 0;
}

.tip-close {
  flex-shrink: 0;
  width: 22px;
  height: 22px;
  display: flex;
  align-items: center;
  justify-content: center;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: inherit;
  font-size: 18px;
  line-height: 1;
  cursor: pointer;
  opacity: 0.65;
}

.tip-close:hover {
  opacity: 1;
  background: rgba(128, 128, 128, 0.2);
}

@media (max-width: 600px) {
  .tip-banner {
    font-size: 12px;
    padding: 8px 12px;
  }
}
</style>