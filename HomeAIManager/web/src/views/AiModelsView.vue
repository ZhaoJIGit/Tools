<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import {
  modelsApi,
  type AiModel,
  type AiModelInput
} from '@/api/models';

const models = ref<AiModel[]>([]);
const loading = ref(false);
const dialogVisible = ref(false);
const editingId = ref('');
const form = reactive<AiModelInput>(emptyForm());

onMounted(() => {
  void load();
});

async function load(): Promise<void> {
  loading.value = true;

  try {
    models.value = await modelsApi.list();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    loading.value = false;
  }
}

function emptyForm(): AiModelInput {
  return {
    name: '',
    providerKey: 'deepseek',
    baseUrl: 'https://api.deepseek.com',
    model: 'deepseek-flash',
    apiKeyEnvVar: 'DEEPSEEK_API_KEY',
    temperature: 0.2,
    maxTokens: 1024,
    thinkingMode: 'Disabled',
    reasoningEffort: null,
    supportsTools: true,
    enabled: true
  };
}

function openCreate(): void {
  editingId.value = '';
  Object.assign(form, emptyForm());
  dialogVisible.value = true;
}

function openEdit(row: unknown): void {
  const model = row as AiModel;
  editingId.value = model.id;
  Object.assign(form, {
    name: model.name,
    providerKey: model.providerKey,
    baseUrl: model.baseUrl,
    model: model.model,
    apiKeyEnvVar: model.apiKeyEnvVar,
    temperature: model.temperature,
    maxTokens: model.maxTokens,
    thinkingMode: model.thinkingMode,
    reasoningEffort: model.reasoningEffort,
    supportsTools: model.supportsTools,
    enabled: model.enabled
  });
  dialogVisible.value = true;
}

async function save(): Promise<void> {
  try {
    if (editingId.value) {
      await modelsApi.update(editingId.value, { ...form });
    } else {
      await modelsApi.create({ ...form });
    }

    dialogVisible.value = false;
    ElMessage.success('已保存');
    await load();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

async function remove(row: unknown): Promise<void> {
  const model = row as AiModel;
  try {
    await ElMessageBox.confirm(`删除模型「${model.name}」？`, '确认', { type: 'warning' });
    await modelsApi.remove(model.id);
    await load();
  } catch (cause) {
    if (cause !== 'cancel') {
      ElMessage.error(cause instanceof Error ? cause.message : String(cause));
    }
  }
}

async function setDefault(row: unknown): Promise<void> {
  const model = row as AiModel;
  try {
    await modelsApi.setDefault(model.id);
    await load();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>AI 模型管理</h2>
        <p>provider、模型名与参数；密钥只从环境变量读取</p>
      </div>
      <el-button type="primary" @click="openCreate">新增模型</el-button>
    </header>

    <el-card shadow="never">
      <el-table :data="models" :loading="loading" empty-text="尚未配置模型">
        <el-table-column prop="name" label="名称" min-width="160" />
        <el-table-column prop="providerKey" label="Provider" width="150" />
        <el-table-column prop="model" label="模型" width="180" />
        <el-table-column prop="thinkingMode" label="思考" width="110" />
        <el-table-column label="默认" width="90">
          <template #default="{ row }">
            <el-tag v-if="row.isDefault" type="success" effect="plain">默认</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="启用" width="90">
          <template #default="{ row }">
            <el-tag :type="row.enabled ? 'success' : 'info'" effect="plain">
              {{ row.enabled ? '是' : '否' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="密钥" width="100">
          <template #default="{ row }">
            {{ row.hasApiKey ? '已配置' : '缺失' }}
          </template>
        </el-table-column>
        <el-table-column label="操作" width="250" fixed="right">
          <template #default="{ row }">
            <el-button size="small" @click="openEdit(row)">编辑</el-button>
            <el-button v-if="!row.isDefault" size="small" @click="setDefault(row)">设为默认</el-button>
            <el-button size="small" type="danger" plain @click="remove(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-dialog v-model="dialogVisible" :title="editingId ? '编辑模型' : '新增模型'" width="560px">
      <el-form label-width="110px">
        <el-form-item label="名称"><el-input v-model="form.name" /></el-form-item>
        <el-form-item label="Provider">
          <el-select v-model="form.providerKey" style="width: 100%">
            <el-option label="DeepSeek" value="deepseek" />
            <el-option label="OpenAI 兼容" value="openai-compatible" />
          </el-select>
        </el-form-item>
        <el-form-item label="BaseUrl"><el-input v-model="form.baseUrl" /></el-form-item>
        <el-form-item label="模型名"><el-input v-model="form.model" /></el-form-item>
        <el-form-item label="密钥环境变量"><el-input v-model="form.apiKeyEnvVar" /></el-form-item>
        <el-form-item label="温度">
          <el-input-number v-model="form.temperature" :min="0" :max="2" :step="0.1" />
        </el-form-item>
        <el-form-item label="MaxTokens">
          <el-input-number v-model="form.maxTokens" :min="1" :max="32000" />
        </el-form-item>
        <el-form-item label="思考模式">
          <el-select v-model="form.thinkingMode" style="width: 100%">
            <el-option label="关闭" value="Disabled" />
            <el-option label="开启" value="Enabled" />
            <el-option label="自动" value="Auto" />
          </el-select>
        </el-form-item>
        <el-form-item label="推理强度">
          <el-select v-model="form.reasoningEffort" clearable style="width: 100%">
            <el-option label="low" value="low" />
            <el-option label="high" value="high" />
            <el-option label="max" value="max" />
          </el-select>
        </el-form-item>
        <el-form-item label="支持工具"><el-switch v-model="form.supportsTools" /></el-form-item>
        <el-form-item label="启用"><el-switch v-model="form.enabled" /></el-form-item>
      </el-form>

      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </div>
</template>
