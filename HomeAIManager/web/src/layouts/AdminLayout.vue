<script setup lang="ts">
import { computed, ref } from 'vue';
import { useRoute } from 'vue-router';
import { Expand, Fold } from '@element-plus/icons-vue';
import { menuItems } from '@/navigation/menu';

const collapsed = ref(false);
const route = useRoute();

const activePath = computed(() => route.path);
const pageTitle = computed(() => String(route.meta.title ?? 'HomeAI'));
</script>

<template>
  <el-container class="layout">
    <el-aside class="layout__aside" :width="collapsed ? '64px' : '220px'">
      <div class="brand">
        <span class="brand__mark">AI</span>
        <span v-show="!collapsed" class="brand__text">
          <strong>HomeAI</strong>
          <small>家庭 AI 管家</small>
        </span>
      </div>

      <el-menu :default-active="activePath" :collapse="collapsed" :collapse-transition="false" router>
        <el-menu-item v-for="item in menuItems" :key="item.path" :index="item.path">
          <el-icon><component :is="item.icon" /></el-icon>
          <template #title>{{ item.title }}</template>
        </el-menu-item>
      </el-menu>
    </el-aside>

    <el-container>
      <el-header class="layout__header">
        <el-button text circle @click="collapsed = !collapsed">
          <el-icon size="18">
            <component :is="collapsed ? Expand : Fold" />
          </el-icon>
        </el-button>
        <span class="layout__title">{{ pageTitle }}</span>
        <span class="spacer" />
        <el-tag type="info" effect="plain">Phase 1</el-tag>
      </el-header>

      <el-main class="layout__main">
        <RouterView />
      </el-main>
    </el-container>
  </el-container>
</template>
