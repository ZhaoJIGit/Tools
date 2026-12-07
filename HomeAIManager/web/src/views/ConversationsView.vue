<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { useRouter } from 'vue-router';
import { ElMessage, ElMessageBox } from 'element-plus';
import { getHome } from '@/api/chat';
import DecisionTimeline from '@/components/DecisionTimeline.vue';
import {
  conversationsApi,
  type Conversation,
  type ConversationMessage,
  type ConversationTimeline
} from '@/api/conversations';

const router = useRouter();
const conversations = ref<Conversation[]>([]);
const messages = ref<ConversationMessage[]>([]);
const timeline = ref<ConversationTimeline | null>(null);
const selectedId = ref('');
const activeTab = ref<'timeline' | 'messages'>('timeline');
const loading = ref(false);
const error = ref('');

onMounted(() => {
  void load();
});

async function load(): Promise<void> {
  loading.value = true;
  error.value = '';

  try {
    const home = await getHome();
    conversations.value = await conversationsApi.list(home.id);

    if (conversations.value.length > 0) {
      await select(conversations.value[0].id);
    }
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : String(cause);
  } finally {
    loading.value = false;
  }
}

async function select(id: string): Promise<void> {
  selectedId.value = id;

  try {
    const [messageList, timelineData] = await Promise.all([
      conversationsApi.messages(id),
      conversationsApi.timeline(id)
    ]);

    messages.value = messageList;
    timeline.value = timelineData;
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

async function remove(row: unknown): Promise<void> {
  const conversation = row as Conversation;
  try {
    await ElMessageBox.confirm(`删除会话「${conversation.title}」？`, '确认', { type: 'warning' });
    await conversationsApi.remove(conversation.id);
    conversations.value = conversations.value.filter((item) => item.id !== conversation.id);

    if (selectedId.value === conversation.id) {
      selectedId.value = '';
      messages.value = [];
      timeline.value = null;
    }
  } catch (cause) {
    if (cause !== 'cancel') {
      ElMessage.error(cause instanceof Error ? cause.message : String(cause));
    }
  }
}

function roleLabel(role: string): string {
  return role === 'user' ? '我' : role === 'assistant' ? 'AI 管家' : role === 'tool' ? '工具' : '系统';
}

function formatTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>对话记录</h2>
        <p>会话、消息与工具调用</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="load">刷新</el-button>
        <el-button type="primary" @click="router.push('/chat')">新建对话</el-button>
      </div>
    </header>

    <el-alert
      v-if="error"
      class="page-section"
      type="error"
      show-icon
      :closable="false"
      :title="error"
    />

    <div class="conversation-layout">
      <el-card class="conversation-list" shadow="never">
        <el-empty v-if="!conversations.length" description="暂无会话" />
        <div
          v-for="conversation in conversations"
          :key="conversation.id"
          :class="['conversation-item', { active: conversation.id === selectedId }]"
          @click="select(conversation.id)"
        >
          <div class="conversation-title">{{ conversation.title }}</div>
          <div class="conversation-meta">
            {{ conversation.messageCount }} 条 · {{ formatTime(conversation.updatedAt) }}
          </div>
          <el-button
            class="conversation-delete"
            size="small"
            text
            type="danger"
            @click.stop="remove(conversation)"
          >
            删除
          </el-button>
        </div>
      </el-card>

      <el-card class="conversation-messages" shadow="never">
        <template #header>
          <el-radio-group v-model="activeTab" size="small">
            <el-radio-button value="timeline">决策时间线</el-radio-button>
            <el-radio-button value="messages">消息原文</el-radio-button>
          </el-radio-group>
        </template>

        <DecisionTimeline v-if="activeTab === 'timeline'" :timeline="timeline" />

        <template v-else>
          <el-empty v-if="!messages.length" description="选择会话查看消息" />
          <div v-for="message in messages" :key="message.id" class="history-message">
            <div class="history-role">{{ roleLabel(message.role) }} · {{ formatTime(message.createdAt) }}</div>
            <div class="history-content">{{ message.content || '（空）' }}</div>
            <div v-if="message.toolCalls?.length" class="chat-tools">
              <el-tag v-for="tool in message.toolCalls" :key="tool.id" size="small" effect="plain">
                {{ tool.name }}
              </el-tag>
            </div>
          </div>
        </template>
      </el-card>
    </div>
  </div>
</template>
