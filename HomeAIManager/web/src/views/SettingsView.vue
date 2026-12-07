<script setup lang="ts">
import PagePlaceholder from '@/components/PagePlaceholder.vue';

const items = [
  'API 基础路径：/api（开发环境由 Vite 代理到 http://localhost:5080）',
  '健康检查：/health/live、/health/ready',
  '适配器：/api/adapters、/api/adapters/{key}/health',
  '日志：src/HomeAI.Api/logs/homeai-YYYYMMDD.log（保留 14 天）',
  '密钥：只从环境变量读取，不写入配置与日志',
  'HA 接入：docs/HOME_ASSISTANT_SETUP.md'
];
</script>

<template>
  <PagePlaceholder
    title="系统设置"
    phase="F1-07"
    description="系统设置与运行参数维护将在 Phase 1 收尾阶段接入。"
    :items="items"
  />
</template>
