<template>
  <div v-if="!isClosed" class="container">
    <div class="text-area">
      <h2>{{ t("notification.title") }}</h2>
      <div class="p" v-html="t('notification.label')"></div>
    </div>
    <div class="close" role="button" @click="close">
      <img src="./../assets/close_24dp_E3E3E3_FILL0_wght400_GRAD0_opsz24.svg" :alt="t('tip.dismiss')" />
    </div>
  </div>
</template>
<style lang="css" scoped>
.close {
  position: relative;
  cursor: pointer;
  right: 0;
}

.text-area {
  /* 手机上 50px 的固定内边距会把文字挤到溢出，跟随视口收放 */
  padding: clamp(20px, 5vw, 50px);
  width: 100%;
}

.p {
  width: 100%;
  position: relative;
  white-space: pre-line;
}

/* 固定在视口中央（原来 absolute + top:48% 是相对文档定位的，页面一滚
   弹窗就跟着跑到屏幕外），高度用 max-height 兜住窄屏，内容长了内部滚 */
.container {
  position: fixed;
  top: 50%;
  left: 50%;
  transform: translate(-50%, -50%);
  width: min(90%, 640px);
  max-height: 80vh;
  overflow-y: auto;
  display: flex;
  padding: 15px;
  background-color: var(--bg);
  justify-content: center;
  border: 5px solid;
  border-color: var(--accent-border);
  border-radius: 10px;
  /* 盖过 sticky 导航栏（z-index:100）和顶部提示条（z-index:20） */
  z-index: 200;
  box-shadow: 0 12px 48px rgba(0, 0, 0, 0.35);
}

@media (max-width: 640px) {
  .container {
    width: 92%;
    border-width: 3px;
    padding: 10px;
  }

  .text-area h2 {
    font-size: 1.3em;
  }
}
</style>
<script lang="ts" setup>
import { ref, onMounted } from 'vue';
import { t } from '../i18n';

/**
 * 首页一次性公告弹窗。
 *
 * SSR 安全 + 可关闭的几个要点：
 *
 * 1. 跟随 App 正常水合（无 Teleport）
 *    弹窗在 SSR 预渲染的静态 HTML 里就有，客户端首帧 isClosed 也为 false，
 *    两端结构一致，水合后 @click="close" 等事件正常挂上。
 *    之前之所以「关不掉」，是 main.ts 里先 await router.isReady() 再 app.use(router)，
 *    初始导航永不触发 → 整页水合没发生 → 所有节点都是无 Vue 实例的 SSR 静态副本，
 *    弹窗的点击事件根本没监听。修复顺序后这里自然就好使了。
 *
 * 2. 外层用 <div> 而不是 <p>
 *    通知内容（v-html）里本身是 <div>，塞进 <p> 是非法嵌套，浏览器解析时
 *    会把 <div> 顶出 <p>，导致水合时结构对不上、整段被客户端重建。
 *
 * 3. 关闭逻辑
 *    先置 isClosed 再持久化；localStorage 读写都 try/catch
 *    （Safari 无痕 / iOS 限制下 setItem 会抛，这里先关弹窗再存，保证一定关得掉）。
 */
const STORAGE_KEY = 'notification';

// 初始两端都为 false：SSR 与客户端首帧都渲染弹窗，水合一致（不会因 v-if 对不上）。
// 已关过的人由 onMounted 读取 localStorage 后再隐藏。
const isClosed = ref(false);

onMounted(() => {
  try {
    isClosed.value = localStorage.getItem(STORAGE_KEY) === 'true';
  } catch {
    // 隐私模式 / 存储被禁用时读不到，当作没关过
    isClosed.value = false;
  }
});

function close() {
  // 先关弹窗：即使下面 setItem 抛异常，弹窗也一定关得掉
  isClosed.value = true;
  try {
    localStorage.setItem(STORAGE_KEY, 'true');
  } catch {
    // 存不进去就算了，本次会话里不再显示
  }
}
</script>
