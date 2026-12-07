<script setup lang="ts">
import { onErrorCaptured, ref } from 'vue';

const errorMessage = ref('');

onErrorCaptured((error) => {
  errorMessage.value = error instanceof Error
    ? error.stack ?? error.message
    : String(error);
  console.error(error);

  // 阻止错误继续向上传播导致整个应用白屏。
  return false;
});

function reload(): void {
  window.location.reload();
}
</script>

<template>
  <div v-if="errorMessage" class="fatal">
    <el-alert
      type="error"
      show-icon
      :closable="false"
      title="页面渲染失败"
    >
      <p>请把下面的错误信息发给我，或点击重新加载。</p>
      <pre class="fatal__detail">{{ errorMessage }}</pre>
      <el-button type="primary" @click="reload">重新加载</el-button>
    </el-alert>
  </div>

  <RouterView v-else />
</template>

<style scoped>
.fatal {
  max-width: 960px;
  margin: 40px auto;
  padding: 0 16px;
}

.fatal__detail {
  margin: 12px 0;
  padding: 12px;
  max-height: 360px;
  overflow: auto;
  background: #f5f7fa;
  border-radius: 6px;
  white-space: pre-wrap;
  word-break: break-word;
  font-size: 12px;
}
</style>
