<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { confirmationsApi } from '@/api/confirmations';
import {
  getHome,
  listModels,
  streamChat,
  type AiModelSummary,
  type ChatToolChip
} from '@/api/chat';

interface ChatMessage {
  role: 'user' | 'assistant';
  content: string;
  tools: ChatToolChip[];
}

const homeId = ref('');
const homeName = ref('');
const models = ref<AiModelSummary[]>([]);
const selectedModelId = ref('');
const conversationId = ref('');
const messages = ref<ChatMessage[]>([]);
const input = ref('');
const streaming = ref(false);
const error = ref('');
const listRef = ref<HTMLElement | null>(null);
let controller: AbortController | null = null;

onMounted(async () => {
  try {
    const [home, modelList] = await Promise.all([getHome(), listModels()]);
    homeId.value = home.id;
    homeName.value = home.name;
    models.value = modelList.filter((model) => model.enabled);
    selectedModelId.value = modelList.find((model) => model.isDefault)?.id ?? modelList[0]?.id ?? '';
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : String(cause);
  }
});

async function send(): Promise<void> {
  const content = input.value.trim();

  if (!content || streaming.value || !homeId.value) {
    return;
  }

  error.value = '';
  input.value = '';
  messages.value.push({ role: 'user', content, tools: [] });

  const assistant: ChatMessage = { role: 'assistant', content: '', tools: [] };
  messages.value.push(assistant);
  streaming.value = true;
  controller = new AbortController();
  await scrollToBottom();

  try {
    await streamChat(
      {
        homeId: homeId.value,
        content,
        conversationId: conversationId.value || undefined,
        modelConfigId: selectedModelId.value || undefined
      },
      (event) => {
        switch (event.type) {
          case 'delta':
            assistant.content += event.text;
            break;

          case 'tool_call':
            assistant.tools.push({ id: event.toolCallId, name: event.toolName });
            break;

          case 'tool_result': {
            const chip = assistant.tools.find((item) => item.id === event.toolCallId);
            if (chip) {
              chip.ok = event.ok;
              chip.message = event.errorMessage;
            }
            break;
          }

          case 'confirmation_required':
            assistant.content += `${assistant.content ? '\n\n' : ''}需要确认：${event.summary}`;
            void settleConfirmation(event.token, event.summary, assistant);
            break;

          case 'verification':
            assistant.content += `${assistant.content ? '\n\n' : ''}${event.summary}`;
            break;

          case 'done':
            conversationId.value = event.conversationId;
            if (!assistant.content && event.content) {
              assistant.content = event.content;
            }
            break;

          case 'error':
            error.value = `${event.message}（${event.code}）`;
            break;
        }

        void scrollToBottom();
      },
      controller.signal
    );
  } catch (cause) {
    if (cause instanceof DOMException && cause.name === 'AbortError') {
      ElMessage.info('已停止生成');
    } else {
      error.value = cause instanceof Error ? cause.message : String(cause);
    }
  } finally {
    streaming.value = false;
    controller = null;
    if (!assistant.content && !assistant.tools.length) {
      assistant.content = '（没有返回内容）';
    }
    await scrollToBottom();
  }
}

async function settleConfirmation(
  token: string,
  summary: string,
  assistant: ChatMessage
): Promise<void> {
  try {
    await ElMessageBox.confirm(
      `${summary}\n\n确认令牌 60 秒内有效，过期后不会执行。`,
      '需要确认',
      {
        confirmButtonText: '确认执行',
        cancelButtonText: '取消',
        type: 'warning',
        distinguishCancelAndClose: true
      }
    );
  } catch {
    try {
      await confirmationsApi.reject(token);
      assistant.content += '\n\n已取消，未执行设备命令。';
    } catch (cause) {
      assistant.content += `\n\n取消失败：${cause instanceof Error ? cause.message : String(cause)}`;
    }

    await scrollToBottom();
    return;
  }

  try {
    const result = await confirmationsApi.confirm(token);

    if (result.status === 'Expired') {
      assistant.content += '\n\n确认已过期，未执行。';
    } else if (result.status === 'Rejected') {
      assistant.content += '\n\n确认已被拒绝，未执行。';
    } else if (result.ok) {
      assistant.content += '\n\n已确认并执行成功。';
    } else {
      assistant.content += `\n\n已确认，但执行失败：${result.errorMessage ?? result.errorCode ?? '未知错误'}`;
    }
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : String(cause);
  }

  await scrollToBottom();
}

function stop(): void {
  controller?.abort();
}

async function scrollToBottom(): Promise<void> {
  await nextTick();
  listRef.value?.scrollTo({ top: listRef.value.scrollHeight, behavior: 'smooth' });
}

function onKeydown(event: Event | KeyboardEvent): void {
  if (!(event instanceof KeyboardEvent)) {
    return;
  }

  if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
    event.preventDefault();
    void send();
  }
}
</script>

<template>
  <div class="page chat-page">
    <header class="page-header">
      <div>
        <h2>AI 对话</h2>
        <p>{{ homeName || '加载中' }} · 通过自然语言控制设备</p>
      </div>
      <el-select v-model="selectedModelId" placeholder="选择模型" style="width: 220px">
        <el-option
          v-for="model in models"
          :key="model.id"
          :label="model.name"
          :value="model.id"
        />
      </el-select>
    </header>

    <el-alert
      v-if="error"
      class="page-section"
      type="error"
      show-icon
      :closable="false"
      :title="error"
    />

    <el-card class="chat-card" shadow="never">
      <div ref="listRef" class="chat-list">
        <el-empty
          v-if="!messages.length"
          description="问点什么，例如：把客厅灯调暗一点"
        />

        <div
          v-for="(message, index) in messages"
          :key="index"
          :class="['chat-row', message.role]"
        >
          <div class="chat-bubble">
            <div class="chat-role">{{ message.role === 'user' ? '我' : 'AI 管家' }}</div>
            <div v-if="message.content" class="chat-content">{{ message.content }}</div>
            <div v-else class="chat-content chat-content--muted">
              {{ streaming ? '思考中…' : '（无内容）' }}
            </div>

            <div v-if="message.tools.length" class="chat-tools">
              <el-tag
                v-for="tool in message.tools"
                :key="tool.id"
                :type="tool.ok === undefined ? 'info' : tool.ok ? 'success' : 'danger'"
                effect="plain"
                size="small"
              >
                {{ tool.name }} {{ tool.ok === undefined ? '…' : tool.ok ? '✓' : '×' }}
              </el-tag>
            </div>
          </div>
        </div>
      </div>

      <div class="chat-input">
        <el-input
          v-model="input"
          type="textarea"
          :rows="2"
          resize="none"
          placeholder="Ctrl + Enter 发送"
          @keydown="onKeydown"
        />
        <div class="chat-actions">
          <el-button v-if="streaming" @click="stop">停止</el-button>
          <el-button type="primary" :loading="streaming" @click="send">发送</el-button>
        </div>
      </div>
    </el-card>
  </div>
</template>
