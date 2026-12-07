<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { getHome } from '@/api/chat';
import { listDevices, type DeviceListItem } from '@/api/devices';
import { scenesApi, type SceneSummary } from '@/api/scenes';
import {
  automationsApi,
  type ActionDefinition,
  type ActionType,
  type AutomationRule,
  type AutomationRun,
  type ConditionNode,
  type ConflictPolicy,
  type TriggerDefinition,
  type TriggerType
} from '@/api/automations';

interface ActionForm {
  type: ActionType;
  deviceId: string;
  capability: string;
  action: string;
  parametersText: string;
  sceneId: string;
  seconds: number;
  message: string;
  continueOnError: boolean;
}

interface AutomationForm {
  name: string;
  enabled: boolean;
  priority: number;
  conflictPolicy: ConflictPolicy;
  cooldownSeconds: number;
  maxRunsPerHour: number;
  continueOnError: boolean;
  triggerType: TriggerType;
  triggerDeviceId: string;
  triggerCapability: string;
  triggerTo: string;
  triggerFrom: string;
  triggerForSeconds: number;
  triggerOp: string;
  triggerValue: number;
  triggerAt: string;
  triggerDays: string[];
  triggerSceneId: string;
  conditionsText: string;
  actions: ActionForm[];
}

const homeId = ref('');
const rules = ref<AutomationRule[]>([]);
const runs = ref<AutomationRun[]>([]);
const devices = ref<DeviceListItem[]>([]);
const scenes = ref<SceneSummary[]>([]);
const loading = ref(false);
const runsLoading = ref(false);
const dialogVisible = ref(false);
const saving = ref(false);
const editingId = ref('');
const form = reactive<AutomationForm>(emptyForm());

const weekDays = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
const triggerOps = ['lt', 'lte', 'gt', 'gte', 'eq', 'neq'];

onMounted(() => {
  void load();
});

function emptyForm(): AutomationForm {
  return {
    name: '',
    enabled: true,
    priority: 50,
    conflictPolicy: 'Skip',
    cooldownSeconds: 0,
    maxRunsPerHour: 0,
    continueOnError: false,
    triggerType: 'device_state',
    triggerDeviceId: '',
    triggerCapability: 'Power',
    triggerTo: 'on',
    triggerFrom: '',
    triggerForSeconds: 0,
    triggerOp: 'lt',
    triggerValue: 50,
    triggerAt: '07:00',
    triggerDays: [...weekDays],
    triggerSceneId: '',
    conditionsText: '',
    actions: [emptyAction()]
  };
}

function emptyAction(type: ActionType = 'device'): ActionForm {
  return {
    type,
    deviceId: '',
    capability: 'Power',
    action: 'on',
    parametersText: '{}',
    sceneId: '',
    seconds: 5,
    message: '',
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

    const [ruleResponse, deviceResponse, sceneResponse] = await Promise.all([
      automationsApi.list(homeId.value),
      listDevices(homeId.value, { limit: 50 }),
      scenesApi.list(homeId.value)
    ]);

    rules.value = Array.isArray(ruleResponse) ? ruleResponse.map(normalizeRule) : [];
    devices.value = Array.isArray(deviceResponse.devices) ? deviceResponse.devices : [];
    scenes.value = Array.isArray(sceneResponse.scenes) ? sceneResponse.scenes : [];
    await loadRuns();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    loading.value = false;
  }
}

async function loadRuns(): Promise<void> {
  if (!homeId.value) {
    return;
  }

  runsLoading.value = true;

  try {
    const runList = await automationsApi.runs(homeId.value);
    runs.value = Array.isArray(runList) ? runList : [];
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    runsLoading.value = false;
  }
}

function deviceCapabilities(deviceId: string): string[] {
  return devices.value.find((device) => device.id === deviceId)?.capabilities ?? [];
}

function deviceName(deviceId?: string | null): string {
  return devices.value.find((device) => device.id === deviceId)?.name ?? deviceId ?? '未选择';
}

function sceneName(sceneId?: string | null): string {
  return scenes.value.find((scene) => scene.id === sceneId)?.name ?? sceneId ?? '未选择';
}

function normalizeRule(rule: AutomationRule): AutomationRule {
  return {
    ...rule,
    id: rule.id,
    name: rule.name ?? '未命名规则',
    enabled: rule.enabled ?? true,
    priority: rule.priority ?? 50,
    conflictPolicy: rule.conflictPolicy ?? 'Skip',
    trigger: rule.trigger ?? { type: 'device_state' },
    conditions: rule.conditions ?? null,
    actions: Array.isArray(rule.actions) ? rule.actions : [],
    continueOnError: rule.continueOnError ?? false,
    cooldownSeconds: rule.cooldownSeconds ?? 0,
    maxRunsPerHour: rule.maxRunsPerHour ?? null
  };
}

function triggerSummary(trigger?: TriggerDefinition | null): string {
  if (!trigger?.type) {
    return '触发器缺失';
  }

  switch (trigger.type) {
    case 'device_state':
      return `${deviceName(trigger.deviceId)} · ${trigger.capability} → ${trigger.to ?? '任意'}`;
    case 'numeric':
      return `${deviceName(trigger.deviceId)} · ${trigger.capability} ${trigger.op} ${trigger.value}`;
    case 'time':
      return `每天 ${trigger.at ?? '--:--'}${trigger.days?.length ? `（${trigger.days.join('/')}）` : ''}`;
    case 'scene':
      return `场景「${sceneName(trigger.sceneId)}」执行后`;
    default:
      return trigger.type;
  }
}

function statusType(status: string): 'success' | 'warning' | 'danger' | 'info' | 'primary' {
  switch (status) {
    case 'Succeeded':
      return 'success';
    case 'PartiallyFailed':
      return 'warning';
    case 'Failed':
      return 'danger';
    case 'Running':
      return 'primary';
    default:
      return 'info';
  }
}

function formatTime(value?: string | null): string {
  return value ? new Date(value).toLocaleString() : '—';
}

function ruleName(id: string): string {
  return rules.value.find((rule) => rule.id === id)?.name ?? id;
}

function prettyJson(value?: string | null): string {
  if (!value) {
    return '—';
  }

  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
}

async function toggle(row: unknown): Promise<void> {
  const rule = row as AutomationRule;

  try {
    const updated = await automationsApi.toggle(rule.id);
    rule.enabled = updated.enabled;
  } catch (cause) {
    rule.enabled = !rule.enabled;
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

function openCreate(): void {
  editingId.value = '';
  Object.assign(form, emptyForm());
  dialogVisible.value = true;
}

function openEdit(row: unknown): void {
  const rule = normalizeRule(row as AutomationRule);
  const trigger = rule.trigger;

  editingId.value = rule.id;
  Object.assign(form, {
    name: rule.name,
    enabled: rule.enabled,
    priority: rule.priority,
    conflictPolicy: rule.conflictPolicy,
    cooldownSeconds: rule.cooldownSeconds,
    maxRunsPerHour: rule.maxRunsPerHour ?? 0,
    continueOnError: rule.continueOnError,
    triggerType: trigger.type,
    triggerDeviceId: trigger.deviceId ?? '',
    triggerCapability: trigger.capability ?? 'Power',
    triggerTo: trigger.to ?? '',
    triggerFrom: trigger.from ?? '',
    triggerForSeconds: trigger.forSeconds ?? 0,
    triggerOp: trigger.op ?? 'lt',
    triggerValue: trigger.value ?? 0,
    triggerAt: trigger.at ?? '07:00',
    triggerDays: trigger.days?.length ? [...trigger.days] : [...weekDays],
    triggerSceneId: trigger.sceneId ?? '',
    conditionsText: rule.conditions ? JSON.stringify(rule.conditions, null, 2) : '',
    actions: (rule.actions ?? []).map((action) => ({
      type: action.type,
      deviceId: action.deviceId ?? '',
      capability: action.capability ?? 'Power',
      action: action.action ?? 'set',
      parametersText: JSON.stringify(action.parameters ?? {}),
      sceneId: action.sceneId ?? '',
      seconds: action.seconds ?? 5,
      message: action.message ?? '',
      continueOnError: action.continueOnError ?? true
    }))
  });

  if (!form.actions.length) {
    form.actions.push(emptyAction());
  }

  dialogVisible.value = true;
}

function addAction(): void {
  form.actions.push(emptyAction());
}

function removeAction(index: number): void {
  form.actions.splice(index, 1);
}

function parseJsonObject(text: string, label: string): Record<string, unknown> {
  try {
    const parsed = JSON.parse(text.trim() || '{}') as unknown;

    if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) {
      throw new Error('not an object');
    }

    return parsed as Record<string, unknown>;
  } catch {
    throw new Error(`${label}不是合法 JSON 对象`);
  }
}

function buildTrigger(): TriggerDefinition {
  switch (form.triggerType) {
    case 'device_state':
      if (!form.triggerDeviceId) {
        throw new Error('请选择触发设备');
      }

      return {
        type: 'device_state',
        deviceId: form.triggerDeviceId,
        capability: form.triggerCapability,
        to: form.triggerTo || null,
        from: form.triggerFrom || null,
        forSeconds: form.triggerForSeconds
      };

    case 'numeric':
      if (!form.triggerDeviceId) {
        throw new Error('请选择数值触发设备');
      }

      return {
        type: 'numeric',
        deviceId: form.triggerDeviceId,
        capability: form.triggerCapability,
        op: form.triggerOp,
        value: form.triggerValue
      };

    case 'time':
      if (!form.triggerAt) {
        throw new Error('请选择触发时间');
      }

      return {
        type: 'time',
        at: form.triggerAt,
        days: form.triggerDays.length ? [...form.triggerDays] : null
      };

    case 'scene':
      if (!form.triggerSceneId) {
        throw new Error('请选择触发场景');
      }

      return { type: 'scene', sceneId: form.triggerSceneId };
  }
}

function buildActions(): ActionDefinition[] {
  return form.actions.map((action, index) => {
    const label = `动作 ${index + 1}`;

    switch (action.type) {
      case 'device':
        if (!action.deviceId) {
          throw new Error(`${label}未选择设备`);
        }

        return {
          type: 'device',
          deviceId: action.deviceId,
          capability: action.capability,
          action: action.action,
          parameters: parseJsonObject(action.parametersText, `${label}参数`),
          continueOnError: action.continueOnError
        };

      case 'scene':
        if (!action.sceneId) {
          throw new Error(`${label}未选择场景`);
        }

        return { type: 'scene', sceneId: action.sceneId };

      case 'delay':
        return { type: 'delay', seconds: Math.max(0, Math.min(3600, action.seconds)) };

      case 'notify':
        if (!action.message.trim()) {
          throw new Error(`${label}缺少通知内容`);
        }

        return { type: 'notify', message: action.message.trim() };
    }
  });
}

async function save(): Promise<void> {
  if (!form.name.trim()) {
    ElMessage.warning('规则名称不能为空');
    return;
  }

  if (!form.actions.length) {
    ElMessage.warning('至少需要一个动作');
    return;
  }

  saving.value = true;

  try {
    const trigger = buildTrigger();
    const actions = buildActions();
    let conditions: ConditionNode | null = null;

    if (form.conditionsText.trim()) {
      conditions = parseJsonObject(form.conditionsText, '条件') as unknown as ConditionNode;
    }

    const input = {
      homeId: homeId.value,
      name: form.name.trim(),
      enabled: form.enabled,
      priority: form.priority,
      conflictPolicy: form.conflictPolicy,
      trigger,
      conditions,
      actions,
      continueOnError: form.continueOnError,
      cooldownSeconds: Math.max(0, form.cooldownSeconds),
      maxRunsPerHour: form.maxRunsPerHour > 0 ? form.maxRunsPerHour : null
    };

    if (editingId.value) {
      await automationsApi.update(editingId.value, input);
    } else {
      await automationsApi.create(input);
    }

    dialogVisible.value = false;
    ElMessage.success('自动化已保存');
    await load();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    saving.value = false;
  }
}

async function remove(row: unknown): Promise<void> {
  const rule = row as AutomationRule;

  try {
    await ElMessageBox.confirm(`删除自动化「${rule.name}」？`, '确认', { type: 'warning' });
    await automationsApi.remove(rule.id);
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
        <h2>自动化管理</h2>
        <p>确定性规则：触发 → 条件 → 冲突仲裁 → 动作；执行记录含触发快照与跳过原因</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="load">刷新</el-button>
        <el-button type="primary" @click="openCreate">新建自动化</el-button>
      </div>
    </header>

    <el-card shadow="never" class="page-section">
      <template #header>
        <div class="scene-header">
          <span>规则列表</span>
          <el-tag type="info" effect="plain">{{ rules.length }} 条</el-tag>
        </div>
      </template>

      <el-table :data="rules" :loading="loading" empty-text="尚未创建自动化">
        <el-table-column prop="name" label="名称" min-width="160" />
        <el-table-column label="触发" min-width="240">
          <template #default="{ row }">{{ triggerSummary(row.trigger) }}</template>
        </el-table-column>
        <el-table-column label="动作" width="80">
          <template #default="{ row }">{{ row.actions?.length ?? 0 }}</template>
        </el-table-column>
        <el-table-column prop="priority" label="优先级" width="90" />
        <el-table-column label="冲突策略" width="110">
          <template #default="{ row }">
            <el-tag effect="plain" type="info">{{ row.conflictPolicy }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="启用" width="90">
          <template #default="{ row }">
            <el-switch v-model="row.enabled" @change="toggle(row)" />
          </template>
        </el-table-column>
        <el-table-column label="操作" width="150" fixed="right">
          <template #default="{ row }">
            <el-button size="small" @click="openEdit(row)">编辑</el-button>
            <el-button size="small" type="danger" plain @click="remove(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card shadow="never">
      <template #header>
        <div class="scene-header">
          <span>执行记录</span>
          <el-button size="small" :loading="runsLoading" @click="loadRuns">刷新记录</el-button>
        </div>
      </template>

      <el-table :data="runs" :loading="runsLoading" empty-text="暂无执行记录">
        <el-table-column type="expand">
          <template #default="{ row }">
            <div class="run-detail">
              <div class="run-detail__label">触发快照</div>
              <pre class="mono">{{ prettyJson(row.triggerSnapshotJson) }}</pre>
              <div class="run-detail__label">条件结果</div>
              <pre class="mono">{{ prettyJson(row.conditionResultJson) }}</pre>
              <div class="run-detail__label">动作结果</div>
              <pre class="mono">{{ prettyJson(row.actionResultJson) }}</pre>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="时间" width="180">
          <template #default="{ row }">{{ formatTime(row.triggeredAt) }}</template>
        </el-table-column>
        <el-table-column label="规则" min-width="160">
          <template #default="{ row }">{{ ruleName(row.automationId) }}</template>
        </el-table-column>
        <el-table-column label="状态" width="140">
          <template #default="{ row }">
            <el-tag :type="statusType(row.status)" effect="plain">{{ row.status }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="skipReason" label="跳过原因" width="160" />
        <el-table-column label="耗时" width="100">
          <template #default="{ row }">{{ row.durationMs ?? 0 }} ms</template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-dialog
      v-model="dialogVisible"
      :title="editingId ? '编辑自动化' : '新建自动化'"
      width="900px"
      top="4vh"
    >
      <el-form label-width="100px">
        <el-row :gutter="12">
          <el-col :span="12">
            <el-form-item label="名称">
              <el-input v-model="form.name" maxlength="100" />
            </el-form-item>
          </el-col>
          <el-col :span="12">
            <el-form-item label="启用">
              <el-switch v-model="form.enabled" />
            </el-form-item>
          </el-col>
        </el-row>

        <el-row :gutter="12">
          <el-col :span="8">
            <el-form-item label="优先级">
              <el-input-number v-model="form.priority" :min="0" :max="100" />
            </el-form-item>
          </el-col>
          <el-col :span="8">
            <el-form-item label="冲突策略">
              <el-select v-model="form.conflictPolicy" style="width: 100%">
                <el-option label="跳过 (Skip)" value="Skip" />
                <el-option label="覆盖 (Override)" value="Override" />
                <el-option label="排队 (Queue)" value="Queue" />
              </el-select>
            </el-form-item>
          </el-col>
          <el-col :span="8">
            <el-form-item label="冷却(秒)">
              <el-input-number v-model="form.cooldownSeconds" :min="0" :max="86400" />
            </el-form-item>
          </el-col>
        </el-row>

        <el-row :gutter="12">
          <el-col :span="8">
            <el-form-item label="每小时上限">
              <el-input-number v-model="form.maxRunsPerHour" :min="0" :max="1000" />
            </el-form-item>
          </el-col>
          <el-col :span="8">
            <el-form-item label="失败继续">
              <el-switch v-model="form.continueOnError" />
            </el-form-item>
          </el-col>
        </el-row>
      </el-form>

      <el-divider content-position="left">触发器</el-divider>

      <el-form label-width="100px">
        <el-form-item label="类型">
          <el-select v-model="form.triggerType" style="width: 240px">
            <el-option label="设备状态" value="device_state" />
            <el-option label="数值阈值" value="numeric" />
            <el-option label="时间" value="time" />
            <el-option label="场景事件" value="scene" />
          </el-select>
        </el-form-item>

        <template v-if="form.triggerType === 'device_state' || form.triggerType === 'numeric'">
          <el-row :gutter="12">
            <el-col :span="12">
              <el-form-item label="设备">
                <el-select v-model="form.triggerDeviceId" filterable style="width: 100%">
                  <el-option
                    v-for="device in devices"
                    :key="device.id"
                    :label="`${device.name}（${device.deviceType}）`"
                    :value="device.id"
                  />
                </el-select>
              </el-form-item>
            </el-col>
            <el-col :span="12">
              <el-form-item label="能力">
                <el-select
                  v-model="form.triggerCapability"
                  filterable
                  allow-create
                  default-first-option
                  style="width: 100%"
                >
                  <el-option
                    v-for="capability in deviceCapabilities(form.triggerDeviceId)"
                    :key="capability"
                    :label="capability"
                    :value="capability"
                  />
                </el-select>
              </el-form-item>
            </el-col>
          </el-row>
        </template>

        <template v-if="form.triggerType === 'device_state'">
          <el-row :gutter="12">
            <el-col :span="8">
              <el-form-item label="变为">
                <el-input v-model="form.triggerTo" placeholder="on / off / true" />
              </el-form-item>
            </el-col>
            <el-col :span="8">
              <el-form-item label="从">
                <el-input v-model="form.triggerFrom" placeholder="可空" />
              </el-form-item>
            </el-col>
            <el-col :span="8">
              <el-form-item label="持续(秒)">
                <el-input-number v-model="form.triggerForSeconds" :min="0" :max="86400" />
              </el-form-item>
            </el-col>
          </el-row>
        </template>

        <template v-if="form.triggerType === 'numeric'">
          <el-row :gutter="12">
            <el-col :span="12">
              <el-form-item label="比较">
                <el-select v-model="form.triggerOp" style="width: 100%">
                  <el-option v-for="op in triggerOps" :key="op" :label="op" :value="op" />
                </el-select>
              </el-form-item>
            </el-col>
            <el-col :span="12">
              <el-form-item label="阈值">
                <el-input-number v-model="form.triggerValue" :step="1" />
              </el-form-item>
            </el-col>
          </el-row>
        </template>

        <template v-if="form.triggerType === 'time'">
          <el-row :gutter="12">
            <el-col :span="8">
              <el-form-item label="时间">
                <el-time-picker
                  v-model="form.triggerAt"
                  format="HH:mm"
                  value-format="HH:mm"
                  placeholder="07:00"
                  style="width: 100%"
                />
              </el-form-item>
            </el-col>
            <el-col :span="16">
              <el-form-item label="星期">
                <el-select v-model="form.triggerDays" multiple style="width: 100%">
                  <el-option v-for="day in weekDays" :key="day" :label="day" :value="day" />
                </el-select>
              </el-form-item>
            </el-col>
          </el-row>
        </template>

        <template v-if="form.triggerType === 'scene'">
          <el-form-item label="场景">
            <el-select v-model="form.triggerSceneId" filterable style="width: 100%">
              <el-option
                v-for="scene in scenes"
                :key="scene.id"
                :label="scene.name"
                :value="scene.id"
              />
            </el-select>
          </el-form-item>
        </template>
      </el-form>

      <el-divider content-position="left">条件（JSON，可空）</el-divider>
      <el-input
        v-model="form.conditionsText"
        type="textarea"
        :autosize="{ minRows: 2, maxRows: 8 }"
        placeholder='{"all":[{"numeric":{"deviceId":"...","capability":"Illuminance","op":"lt","value":50}}]}'
      />

      <el-divider content-position="left">动作</el-divider>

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

        <el-form label-width="80px">
          <el-form-item label="类型">
            <el-select v-model="action.type" style="width: 200px">
              <el-option label="设备" value="device" />
              <el-option label="场景" value="scene" />
              <el-option label="延时" value="delay" />
              <el-option label="通知" value="notify" />
            </el-select>
          </el-form-item>

          <template v-if="action.type === 'device'">
            <el-row :gutter="12">
              <el-col :span="10">
                <el-form-item label="设备">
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
                <el-form-item label="能力">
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
                <el-form-item label="指令">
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
                  </el-select>
                </el-form-item>
              </el-col>
            </el-row>
            <el-form-item label="参数 JSON">
              <el-input
                v-model="action.parametersText"
                type="textarea"
                :autosize="{ minRows: 1, maxRows: 3 }"
                placeholder='{"value": 60}'
              />
            </el-form-item>
          </template>

          <template v-if="action.type === 'scene'">
            <el-form-item label="场景">
              <el-select v-model="action.sceneId" filterable style="width: 100%">
                <el-option
                  v-for="scene in scenes"
                  :key="scene.id"
                  :label="scene.name"
                  :value="scene.id"
                />
              </el-select>
            </el-form-item>
          </template>

          <template v-if="action.type === 'delay'">
            <el-form-item label="秒">
              <el-input-number v-model="action.seconds" :min="0" :max="3600" />
            </el-form-item>
          </template>

          <template v-if="action.type === 'notify'">
            <el-form-item label="内容">
              <el-input v-model="action.message" />
            </el-form-item>
          </template>
        </el-form>
      </div>

      <el-button size="small" @click="addAction">添加动作</el-button>

      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="saving" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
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

.run-detail {
  padding: 8px 16px;
}

.run-detail__label {
  margin: 8px 0 4px;
  color: #909399;
  font-size: 12px;
}

.run-detail pre {
  margin: 0;
  padding: 8px;
  max-height: 220px;
  overflow: auto;
  background: #f5f7fa;
  border-radius: 6px;
  white-space: pre-wrap;
  word-break: break-word;
}
</style>
