<script setup lang="ts">
import PagePlaceholder from '@/components/PagePlaceholder.vue';
</script>

<template>
  <PagePlaceholder
    title="设备操作日志"
    phase="F3-02"
    description="设备命令审计将在统一控制接口接入后展示。"
    :items="[
      '设备、能力、动作与参数',
      'Succeeded / Unverified / Failed / Timeout / Offline',
      '操作来源：AI、用户、场景、自动化',
      '执行后状态验证结果'
    ]"
  />
</template>
