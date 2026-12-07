<script setup lang="ts">
import { computed } from 'vue';
import type { ConversationTimeline, TimelineMessage } from '@/api/conversations';
import type { ToolInvocationRecord } from '@/api/toolInvocations';

interface MismatchView {
  scope?: string;
  expected?: string;
  actual?: string;
  errorCode?: string | null;
  message?: string | null;
}

interface ParsedInvocation {
  errorCode?: string | null;
  errorMessage?: string | null;
  verification?: {
    verified: boolean;
    mismatches: MismatchView[];
  } | null;
}

interface TimelineEvent {
  key: string;
  at: string;
  order: number;
  kind: 'context' | 'message' | 'tool';
  message?: TimelineMessage;
  invocation?: ToolInvocationRecord;
}

const props = defineProps<{
  timeline: ConversationTimeline | null;
}>();

const events = computed<TimelineEvent[]>(() => {
  if (!props.timeline) {
    return [];
  }

  const list: TimelineEvent[] = [
    {
      key: 'context',
      at: props.timeline.conversation.createdAt,
      order: 0,
      kind: 'context'
    }
  ];

  for (const message of props.timeline.messages) {
    list.push({
      key: `m-${message.id}`,
      at: message.createdAt,
      order: 1,
      kind: 'message',
      message
    });
  }

  for (const invocation of props.timeline.invocations) {
    list.push({
      key: `t-${invocation.id}`,
      at: invocation.createdAt,
      order: 2,
      kind: 'tool',
      invocation
    });
  }

  return list.sort(
    (left, right) =>
      Date.parse(left.at) - Date.parse(right.at) || left.order - right.order
  );
});

const parsedById = computed(() => {
  const map = new Map<string, ParsedInvocation>();

  for (const invocation of props.timeline?.invocations ?? []) {
    map.set(invocation.id, parseInvocation(invocation));
  }

  return map;
});

function parseInvocation(invocation: ToolInvocationRecord): ParsedInvocation {
  try {
    const parsed = JSON.parse(invocation.resultJson) as {
      result?: { error?: { code?: string; message?: string } };
      verification?: { verified?: boolean; mismatches?: MismatchView[] };
    };

    return {
      errorCode: parsed.result?.error?.code ?? invocation.errorCode,
      errorMessage: parsed.result?.error?.message ?? null,
      verification: parsed.verification
        ? {
            verified: parsed.verification.verified ?? false,
            mismatches: parsed.verification.mismatches ?? []
          }
        : null
    };
  } catch {
    return { errorCode: invocation.errorCode, verification: null };
  }
}

function parsed(invocation: ToolInvocationRecord): ParsedInvocation {
  return parsedById.value.get(invocation.id) ?? parseInvocation(invocation);
}

function mismatches(invocation: ToolInvocationRecord): MismatchView[] {
  return parsed(invocation).verification?.mismatches ?? [];
}

function roleLabel(role: string): string {
  switch (role) {
    case 'user':
      return '用户';
    case 'assistant':
      return 'AI 回复';
    case 'tool':
      return '工具结果';
    default:
      return '系统';
  }
}

function roleTagType(role: string): 'success' | 'warning' | 'danger' | 'info' | 'primary' {
  switch (role) {
    case 'user':
      return 'primary';
    case 'assistant':
      return 'success';
    case 'tool':
      return 'info';
    default:
      return 'warning';
  }
}

function statusTagType(status: string): 'success' | 'warning' | 'danger' | 'info' {
  switch (status) {
    case 'Succeeded':
      return 'success';
    case 'Failed':
      return 'danger';
    case 'Rejected':
    case 'Timeout':
      return 'warning';
    default:
      return 'info';
  }
}

function eventType(event: TimelineEvent): 'primary' | 'success' | 'warning' | 'danger' | 'info' {
  if (event.kind === 'context') {
    return 'info';
  }

  if (event.kind === 'message') {
    return roleTagType(event.message!.role);
  }

  return statusTagType(event.invocation!.status);
}

function formatTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

function prettyJson(value: string): string {
  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
}
</script>

<template>
  <el-empty v-if="!timeline" description="选择会话查看决策时间线" />

  <div v-else class="timeline">
    <el-descriptions :column="3" border class="timeline__summary">
      <el-descriptions-item label="模型">
        {{ timeline.conversation.modelName ?? timeline.context.modelName ?? '未记录' }}
      </el-descriptions-item>
      <el-descriptions-item label="历史消息">
        {{ timeline.context.historyMessages }}
      </el-descriptions-item>
      <el-descriptions-item label="摘要">
        {{ timeline.context.summaryIncluded ? '已注入' : '无' }}
      </el-descriptions-item>
      <el-descriptions-item label="工具调用">
        {{ timeline.summary.toolCalls }}
      </el-descriptions-item>
      <el-descriptions-item label="失败">
        {{ timeline.summary.failures }}
      </el-descriptions-item>
      <el-descriptions-item label="工具总耗时">
        {{ timeline.summary.totalDurationMs }} ms
      </el-descriptions-item>
    </el-descriptions>

    <el-timeline class="timeline__list">
      <el-timeline-item
        v-for="event in events"
        :key="event.key"
        :timestamp="formatTime(event.at)"
        placement="top"
        :type="eventType(event)"
      >
        <template v-if="event.kind === 'context'">
          <div class="timeline__title">上下文构建</div>
          <div class="timeline__body">
            模型：{{ timeline.conversation.modelName ?? '未记录' }}；
            历史消息：{{ timeline.context.historyMessages }} 条；
            摘要：{{ timeline.context.summaryIncluded ? '已注入' : '无' }}。
          </div>
        </template>

        <template v-else-if="event.kind === 'message'">
          <div class="timeline__title">
            <el-tag :type="roleTagType(event.message!.role)" effect="plain" size="small">
              {{ roleLabel(event.message!.role) }}
            </el-tag>
            <span v-if="event.message!.modelName" class="timeline__meta">
              {{ event.message!.modelName }}
            </span>
          </div>

          <el-collapse v-if="event.message!.reasoningContent" class="timeline__collapse">
            <el-collapse-item title="思考过程（仅审计展示，不回传模型）">
              <pre class="timeline__pre">{{ event.message!.reasoningContent }}</pre>
            </el-collapse-item>
          </el-collapse>

          <div class="timeline__body">{{ event.message!.content || '（空）' }}</div>

          <div v-if="event.message!.toolCalls?.length" class="timeline__tags">
            <el-tag
              v-for="tool in event.message!.toolCalls"
              :key="tool.id"
              size="small"
              effect="plain"
            >
              {{ tool.name }}
            </el-tag>
          </div>
        </template>

        <template v-else>
          <div class="timeline__title">
            <strong>{{ event.invocation!.toolName }}</strong>
            <el-tag :type="statusTagType(event.invocation!.status)" effect="plain" size="small">
              {{ event.invocation!.status }}
            </el-tag>
            <span class="timeline__meta">{{ event.invocation!.durationMs }} ms</span>
          </div>

          <el-alert
            v-if="parsed(event.invocation!).verification && !parsed(event.invocation!).verification!.verified"
            type="warning"
            :closable="false"
            show-icon
            :title="`验证差异：${mismatches(event.invocation!).length} 项`"
          >
            <ul class="timeline__mismatches">
              <li v-for="(mismatch, index) in mismatches(event.invocation!)" :key="index">
                <span>{{ mismatch.scope }}</span>
                期望「{{ mismatch.expected }}」，实际「{{ mismatch.actual }}」
                <span v-if="mismatch.message">（{{ mismatch.message }}）</span>
              </li>
            </ul>
          </el-alert>

          <div v-if="parsed(event.invocation!).errorCode" class="timeline__error">
            {{ parsed(event.invocation!).errorCode }}：{{ parsed(event.invocation!).errorMessage }}
          </div>

          <el-collapse class="timeline__collapse">
            <el-collapse-item title="参数、结果与验证">
              <div class="timeline__label">参数</div>
              <pre class="timeline__pre">{{ prettyJson(event.invocation!.argumentsJson) }}</pre>
              <div class="timeline__label">结果</div>
              <pre class="timeline__pre">{{ prettyJson(event.invocation!.resultJson) }}</pre>
            </el-collapse-item>
          </el-collapse>
        </template>
      </el-timeline-item>
    </el-timeline>
  </div>
</template>

<style scoped>
.timeline__summary {
  margin-bottom: 18px;
}

.timeline__list {
  padding-left: 4px;
}

.timeline__title {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 6px;
}

.timeline__meta {
  color: #909399;
  font-size: 12px;
}

.timeline__body {
  white-space: pre-wrap;
  word-break: break-word;
  color: #303133;
}

.timeline__tags {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 8px;
}

.timeline__collapse {
  margin-top: 8px;
}

.timeline__label {
  margin: 8px 0 4px;
  color: #909399;
  font-size: 12px;
}

.timeline__pre {
  margin: 0;
  padding: 8px;
  max-height: 260px;
  overflow: auto;
  background: #f5f7fa;
  border-radius: 6px;
  white-space: pre-wrap;
  word-break: break-word;
}

.timeline__mismatches {
  margin: 4px 0 0;
  padding-left: 18px;
}

.timeline__error {
  margin-top: 6px;
  color: #f56c6c;
  font-size: 13px;
}
</style>
