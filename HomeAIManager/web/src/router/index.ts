import { createRouter, createWebHistory } from 'vue-router';
import AdminLayout from '@/layouts/AdminLayout.vue';

const router = createRouter({
  history: createWebHistory(),
  routes: [
    {
      path: '/',
      component: AdminLayout,
      redirect: '/dashboard',
      children: [
        {
          path: 'dashboard',
          name: 'dashboard',
          component: () => import('@/views/DashboardView.vue'),
          meta: { title: '首页仪表盘' }
        },
        {
          path: 'chat',
          name: 'chat',
          component: () => import('@/views/ChatView.vue'),
          meta: { title: 'AI 对话' }
        },
        {
          path: 'home',
          name: 'home',
          component: () => import('@/views/HomesView.vue'),
          meta: { title: '家庭管理' }
        },
        {
          path: 'rooms',
          name: 'rooms',
          component: () => import('@/views/RoomsView.vue'),
          meta: { title: '房间管理' }
        },
        {
          path: 'devices',
          name: 'devices',
          component: () => import('@/views/DevicesView.vue'),
          meta: { title: '设备管理' }
        },
        {
          path: 'scenes',
          name: 'scenes',
          component: () => import('@/views/ScenesView.vue'),
          meta: { title: '场景管理' }
        },
        {
          path: 'automations',
          name: 'automations',
          component: () => import('@/views/AutomationsView.vue'),
          meta: { title: '自动化管理' }
        },
        {
          path: 'ai-models',
          name: 'ai-models',
          component: () => import('@/views/AiModelsView.vue'),
          meta: { title: 'AI 模型管理' }
        },
        {
          path: 'conversations',
          name: 'conversations',
          component: () => import('@/views/ConversationsView.vue'),
          meta: { title: '对话记录' }
        },
        {
          path: 'tool-calls',
          name: 'tool-calls',
          component: () => import('@/views/ToolCallsView.vue'),
          meta: { title: '工具调用记录' }
        },
        {
          path: 'command-logs',
          name: 'command-logs',
          component: () => import('@/views/CommandLogsView.vue'),
          meta: { title: '设备操作日志' }
        },
        {
          path: 'virtual-console',
          name: 'virtual-console',
          component: () => import('@/views/VirtualConsoleView.vue'),
          meta: { title: '虚拟设备控制台' }
        },
        {
          path: 'settings',
          name: 'settings',
          component: () => import('@/views/SettingsView.vue'),
          meta: { title: '系统设置' }
        }
      ]
    },
    {
      path: '/:pathMatch(.*)*',
      redirect: '/dashboard'
    }
  ]
});

export default router;
