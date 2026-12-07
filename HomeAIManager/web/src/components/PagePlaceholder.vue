<script setup lang="ts">
withDefaults(
  defineProps<{
    title: string;
    phase: string;
    description: string;
    items?: string[];
  }>(),
  {
    items: () => []
  }
);
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>{{ title }}</h2>
        <p>{{ description }}</p>
      </div>
      <el-tag type="info" effect="plain">{{ phase }}</el-tag>
    </header>

    <el-card shadow="never">
      <el-empty :description="`该页面将在 ${phase} 接入真实数据`" />
      <ul v-if="items.length > 0" class="page-list">
        <li v-for="item in items" :key="item">{{ item }}</li>
      </ul>
    </el-card>
  </div>
</template>
