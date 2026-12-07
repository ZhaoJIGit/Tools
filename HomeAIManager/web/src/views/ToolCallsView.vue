<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { ElMessage } from 'element-plus';
import { toolInvocationsApi, type ToolInvocationRecord } from '@/api/toolInvocations';

const invocations = ref<ToolInvocationRecord[]>([]);
const loading = ref(false);
const conversationFilter = ref('');

onMounted(() => {
  void load();
});

async function load(): Promise<void> {
  loading.value = true;

  try {
    invocations.value = await toolInvocationsApi.list(
      conversationFilter.value.trim() || undefined
    );
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    loading.value = false;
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
  <div class="page">
    <header class="page-header">
      <div>
        <h2>工具调用记录</h2>
        <p>工具参数、执行结果、验证差异与耗时；用于排查假成功与失败原因</p>
      </div>
      <div class="page-actions">
        <el-input
          v-model="conversationFilter"
          placeholder="会话 ID（可选）"
          clearable
          style="width: 260px"
          @keyup.enter="load"
        />
        <el-button :loading="loading" @click="load">刷新</el-button>
      </div>
    </header>

    <el-card shadow="never">
      <el-table :data="invocations" :loading="loading" empty-text="暂无工具调用记录">
        <el-table-column type="expand">
          <template #default="{ row }">
            <div class="invocation-detail">
              <div class="invocation-detail__label">参数</div>
              <pre class="mono">{{ prettyJson(row.argumentsJson) }}</pre>
              <div class="invocation-detail__label">结果与验证</div>
              <pre class="mono">{{ prettyJson(row.resultJson) }}</pre>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="时间" width="180">
          <template #default="{ row }">{{ formatTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column prop="toolName" label="工具" min-width="150" />
        <el-table-column label="状态" width="120">
          <template #default="{ row }">
            <el-tag :type="statusTagType(row.status)" effect="plain">{{ row.status }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="errorCode" label="错误码" width="180" />
        <el-table-column label="耗时" width="90">
          <template #default="{ row }">{{ row.durationMs }} ms</template>
        </el-table-column>
        <el-table-column label="会话" min-width="160">
          <template #default="{ row }">
            <span class="mono">{{ row.conversationId ?? '—' }}</span>
          </template>
        </el-table-column>
        <el-table-column label="关联 ID" min-width="160">
          <template #default="{ row }">
            <span class="mono">{{ row.correlationId ?? '—' }}</span>
          </template>
        </el-table-column>
      </el-table>
    </el-card>
  </div>
</template>

<style scoped>
.invocation-detail {
  padding: 8px 16px;
}

.invocation-detail__label {
  margin: 8px 0 4px;
  color: #909399;
  font-size: 12px;
}

.invocation-detail pre {
  margin: 0;
  padding: 8px;
  max-height: 240px;
  overflow: auto;
  background: #f5f7fa;
  border-radius: 6px;
  white-space: pre-wrap;
  word-break: break-word;
}
</style>
