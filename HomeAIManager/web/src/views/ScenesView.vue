<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { getHome } from '@/api/chat';
import { listDevices, type DeviceListItem } from '@/api/devices';
import { scenesApi, type SceneSummary } from '@/api/scenes';

interface SceneActionForm {
  deviceId: string;
  capability: string;
  action: string;
  parametersText: string;
  delayMs: number;
  continueOnError: boolean;
}

interface SceneForm {
  name: string;
  description: string;
  icon: string;
  enabled: boolean;
  actions: SceneActionForm[];
}

const homeId = ref('');
const scenes = ref<SceneSummary[]>([]);
const devices = ref<DeviceListItem[]>([]);
const loading = ref(false);
const runningId = ref('');
const result = ref('');
const dialogVisible = ref(false);
const saving = ref(false);
const editingId = ref('');
const form = reactive<SceneForm>(emptyForm());

onMounted(() => {
  void load();
});

function emptyForm(): SceneForm {
  return {
    name: '',
    description: '',
    icon: '',
    enabled: true,
    actions: [emptyAction()]
  };
}

function emptyAction(): SceneActionForm {
  return {
    deviceId: '',
    capability: 'Power',
    action: 'on',
    parametersText: '{}',
    delayMs: 0,
    continueOnError: true
  };
}

async function load(): Promise<void> {
  loading.value = true;

  try {
    if (!homeId.value) {
      const home = await getHome();
      homeId.value = home.id;
    }

    const [sceneResponse, deviceResponse] = await Promise.all([
      scenesApi.list(homeId.value),
      listDevices(homeId.value, { limit: 50 })
    ]);

    scenes.value = sceneResponse.scenes;
    devices.value = deviceResponse.devices;
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    loading.value = false;
  }
}

async function execute(scene: SceneSummary): Promise<void> {
  runningId.value = scene.id;
  result.value = '';

  try {
    const execution = await scenesApi.execute(homeId.value, scene.id);
    result.value = `${scene.name}：${execution.status}（${execution.steps.length} 个步骤）`;

    if (execution.status !== 'Succeeded') {
      ElMessage.warning(execution.message ?? `场景状态：${execution.status}`);
    }
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    runningId.value = '';
  }
}

function openCreate(): void {
  editingId.value = '';
  Object.assign(form, emptyForm());
  dialogVisible.value = true;
}

async function openEdit(scene: SceneSummary): Promise<void> {
  try {
    const detail = await scenesApi.get(homeId.value, scene.id);
    editingId.value = scene.id;
    Object.assign(form, {
      name: detail.name,
      description: detail.description ?? '',
      icon: detail.icon ?? '',
      enabled: detail.enabled,
      actions: detail.actions.map((action) => ({
        deviceId: action.deviceId ?? '',
        capability: action.capability,
        action: action.action,
        parametersText: JSON.stringify(action.parameters ?? {}),
        delayMs: action.delayMs,
        continueOnError: action.continueOnError
      }))
    });

    if (!form.actions.length) {
      form.actions.push(emptyAction());
    }

    dialogVisible.value = true;
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

function addAction(): void {
  form.actions.push(emptyAction());
}

function removeAction(index: number): void {
  form.actions.splice(index, 1);
}

function deviceCapabilities(deviceId: string): string[] {
  return devices.value.find((device) => device.id === deviceId)?.capabilities ?? [];
}

function parseParameters(text: string, index: number): Record<string, unknown> {
  try {
    const parsed = JSON.parse(text.trim() || '{}') as unknown;

    if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) {
      throw new Error('not an object');
    }

    return parsed as Record<string, unknown>;
  } catch {
    throw new Error(`动作 ${index + 1} 的参数不是合法 JSON 对象`);
  }
}

async function save(): Promise<void> {
  if (!form.name.trim()) {
    ElMessage.warning('场景名称不能为空');
    return;
  }

  if (!form.actions.length) {
    ElMessage.warning('至少需要一个动作');
    return;
  }

  saving.value = true;

  try {
    const actions = form.actions.map((action, index) => {
      if (!action.deviceId) {
        throw new Error(`动作 ${index + 1} 未选择设备`);
      }

      if (!action.capability.trim() || !action.action.trim()) {
        throw new Error(`动作 ${index + 1} 缺少能力或指令`);
      }

      return {
        deviceId: action.deviceId,
        capability: action.capability,
        action: action.action,
        parameters: parseParameters(action.parametersText, index),
        stepOrder: index,
        delayMs: Math.max(0, action.delayMs),
        continueOnError: action.continueOnError
      };
    });

    const input = {
      name: form.name.trim(),
      description: form.description.trim() || null,
      icon: form.icon.trim() || null,
      enabled: form.enabled,
      actions
    };

    if (editingId.value) {
      await scenesApi.update(homeId.value, editingId.value, input);
    } else {
      await scenesApi.create(homeId.value, input);
    }

    dialogVisible.value = false;
    ElMessage.success('场景已保存');
    await load();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    saving.value = false;
  }
}

async function remove(scene: SceneSummary): Promise<void> {
  try {
    await ElMessageBox.confirm(`删除场景「${scene.name}」？`, '确认', { type: 'warning' });
    await scenesApi.remove(homeId.value, scene.id);
    ElMessage.success('已删除');
    await load();
  } catch (cause) {
    if (cause !== 'cancel') {
      ElMessage.error(cause instanceof Error ? cause.message : String(cause));
    }
  }
}
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>场景管理</h2>
        <p>{{ result || '创建场景、编排动作顺序，执行结果逐步骤返回' }}</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="load">刷新</el-button>
        <el-button type="primary" @click="openCreate">新建场景</el-button>
      </div>
    </header>

    <el-row :gutter="16">
      <el-col v-for="scene in scenes" :key="scene.id" :xs="24" :sm="12" :lg="8">
        <el-card class="scene-card" shadow="never">
          <template #header>
            <div class="scene-header">
              <span>{{ scene.name }}</span>
              <el-tag v-if="scene.isBuiltIn" type="info" effect="plain" size="small">内置</el-tag>
            </div>
          </template>

          <p class="page-meta">{{ scene.description || '暂无描述' }}</p>

          <div class="page-actions">
            <el-button
              type="primary"
              :loading="runningId === scene.id"
              :disabled="!scene.enabled"
              @click="execute(scene)"
            >
              执行
            </el-button>
            <el-button @click="openEdit(scene)">编辑</el-button>
            <el-button
              v-if="!scene.isBuiltIn"
              type="danger"
              plain
              @click="remove(scene)"
            >
              删除
            </el-button>
          </div>
        </el-card>
      </el-col>
    </el-row>

    <el-empty v-if="!loading && !scenes.length" description="暂无场景" />

    <el-dialog
      v-model="dialogVisible"
      :title="editingId ? '编辑场景' : '新建场景'"
      width="820px"
      top="6vh"
    >
      <el-form label-width="90px">
        <el-form-item label="名称">
          <el-input v-model="form.name" maxlength="64" show-word-limit />
        </el-form-item>
        <el-form-item label="描述">
          <el-input v-model="form.description" maxlength="256" />
        </el-form-item>
        <el-form-item label="图标">
          <el-input v-model="form.icon" placeholder="Element Plus 图标名，可空" />
        </el-form-item>
        <el-form-item label="启用">
          <el-switch v-model="form.enabled" />
        </el-form-item>
      </el-form>

      <div class="editor-section">
        <div class="editor-section__header">
          <strong>动作（按顺序执行）</strong>
          <el-button size="small" @click="addAction">添加动作</el-button>
        </div>

        <div v-for="(action, index) in form.actions" :key="index" class="action-card">
          <div class="action-card__header">
            <span>动作 {{ index + 1 }}</span>
            <el-button
              size="small"
              type="danger"
              text
              :disabled="form.actions.length === 1"
              @click="removeAction(index)"
            >
              移除
            </el-button>
          </div>

          <el-row :gutter="12">
            <el-col :span="10">
              <el-form-item label="设备" label-width="60px">
                <el-select v-model="action.deviceId" filterable style="width: 100%">
                  <el-option
                    v-for="device in devices"
                    :key="device.id"
                    :label="`${device.name}（${device.deviceType}）`"
                    :value="device.id"
                  />
                </el-select>
              </el-form-item>
            </el-col>
            <el-col :span="7">
              <el-form-item label="能力" label-width="48px">
                <el-select
                  v-model="action.capability"
                  filterable
                  allow-create
                  default-first-option
                  style="width: 100%"
                >
                  <el-option
                    v-for="capability in deviceCapabilities(action.deviceId)"
                    :key="capability"
                    :label="capability"
                    :value="capability"
                  />
                </el-select>
              </el-form-item>
            </el-col>
            <el-col :span="7">
              <el-form-item label="指令" label-width="48px">
                <el-select
                  v-model="action.action"
                  filterable
                  allow-create
                  default-first-option
                  style="width: 100%"
                >
                  <el-option label="on" value="on" />
                  <el-option label="off" value="off" />
                  <el-option label="set" value="set" />
                  <el-option label="toggle" value="toggle" />
                  <el-option label="open" value="open" />
                  <el-option label="close" value="close" />
                  <el-option label="lock" value="lock" />
                  <el-option label="unlock" value="unlock" />
                </el-select>
              </el-form-item>
            </el-col>
          </el-row>

          <el-form-item label="参数 JSON" label-width="80px">
            <el-input
              v-model="action.parametersText"
              type="textarea"
              :autosize="{ minRows: 1, maxRows: 4 }"
              placeholder='{"value": 60}'
            />
          </el-form-item>

          <el-row :gutter="12">
            <el-col :span="12">
              <el-form-item label="延时(ms)" label-width="80px">
                <el-input-number v-model="action.delayMs" :min="0" :max="600000" />
              </el-form-item>
            </el-col>
            <el-col :span="12">
              <el-form-item label="失败继续" label-width="80px">
                <el-switch v-model="action.continueOnError" />
              </el-form-item>
            </el-col>
          </el-row>
        </div>
      </div>

      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="saving" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.editor-section {
  margin-top: 8px;
}

.editor-section__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 12px;
}

.action-card {
  padding: 12px;
  margin-bottom: 12px;
  border: 1px solid #e4e7ed;
  border-radius: 8px;
  background: #fafbfc;
}

.action-card__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 8px;
  color: #606266;
}
</style>
