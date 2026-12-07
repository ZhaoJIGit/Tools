import type { Component } from 'vue';
import {
  Aim,
  ChatDotRound,
  Cpu,
  Document,
  Grid,
  House,
  MagicStick,
  Monitor,
  Odometer,
  Setting,
  Timer,
  Tools
} from '@element-plus/icons-vue';

export interface MenuItem {
  path: string;
  title: string;
  icon: Component;
}

export const menuItems: MenuItem[] = [
  { path: '/dashboard', title: '首页仪表盘', icon: Odometer },
  { path: '/chat', title: 'AI 对话', icon: ChatDotRound },
  { path: '/home', title: '家庭管理', icon: House },
  { path: '/rooms', title: '房间管理', icon: Grid },
  { path: '/devices', title: '设备管理', icon: Monitor },
  { path: '/scenes', title: '场景管理', icon: MagicStick },
  { path: '/automations', title: '自动化管理', icon: Timer },
  { path: '/ai-models', title: 'AI 模型管理', icon: Cpu },
  { path: '/conversations', title: '对话记录', icon: ChatDotRound },
  { path: '/tool-calls', title: '工具调用记录', icon: Tools },
  { path: '/command-logs', title: '设备操作日志', icon: Document },
  { path: '/virtual-console', title: '虚拟设备控制台', icon: Aim },
  { path: '/settings', title: '系统设置', icon: Setting }
];
