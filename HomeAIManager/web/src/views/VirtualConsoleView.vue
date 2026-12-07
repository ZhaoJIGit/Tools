<script setup lang="ts">
import PagePlaceholder from '@/components/PagePlaceholder.vue';
</script>

<template>
  <PagePlaceholder
    title="虚拟设备控制台"
    phase="F3-03"
    description="虚拟家庭、故障注入与传感器事件将在设备适配器阶段接入。"
    :items="[
      '10 个逻辑灯、15 个墙壁开关、3 台空调、3 套窗帘',
      '离线、超时、拒绝、延迟与状态漂移注入',
      '毫米波、门窗、温湿度事件模拟',
      '一键重置虚拟世界'
    ]"
  />
</template>
