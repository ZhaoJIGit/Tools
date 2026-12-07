<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { ElMessage } from 'element-plus';
import { getHome } from '@/api/chat';
import {
  homeStateApi,
  type EnvironmentSnapshot,
  type HomeGasState,
  type HomeLockState,
  type HomeSnapshot,
  type OccupancyState
} from '@/api/homeState';
import { suggestionsApi, type Suggestion, type SuggestionSeverity } from '@/api/suggestions';
import { useSystemStore } from '@/stores/system';
import type { AdapterHealthStatus } from '@/types/api';

const store = useSystemStore();

const homeId = ref('');
const homeStatus = ref<HomeSnapshot | null>(null);
const environment = ref<EnvironmentSnapshot | null>(null);
const suggestions = ref<Suggestion[]>([]);
const stateLoading = ref(false);

const liveOk = computed(() => store.live?.status === 'ok');
const readyOk = computed(() => store.ready?.status === 'ready');

function adapterTagType(status: AdapterHealthStatus): 'success' | 'warning' | 'danger' | 'info' {
  switch (status) {
    case 'Healthy':
      return 'success';
    case 'Degraded':
      return 'warning';
    case 'Unavailable':
      return 'danger';
    default:
      return 'info';
  }
}

function occupancyLabel(state?: OccupancyState): string {
  switch (state) {
    case 'Occupied':
      return '有人';
    case 'Empty':
      return '无人';
    default:
      return '未知';
  }
}

function occupancyTagType(state?: OccupancyState): 'success' | 'warning' | 'info' {
  switch (state) {
    case 'Occupied':
      return 'success';
    case 'Empty':
      return 'warning';
    default:
      return 'info';
  }
}

function lockLabel(state?: HomeLockState): string {
  switch (state) {
    case 'Locked':
      return '已上锁';
    case 'Unlocked':
      return '未上锁';
    default:
      return '未知';
  }
}

function lockTagType(state?: HomeLockState): 'success' | 'danger' | 'info' {
  switch (state) {
    case 'Locked':
      return 'success';
    case 'Unlocked':
      return 'danger';
    default:
      return 'info';
  }
}

function gasLabel(state?: HomeGasState): string {
  switch (state) {
    case 'Normal':
      return '正常';
    case 'Alert':
      return '告警';
    default:
      return '未知';
  }
}

function gasTagType(state?: HomeGasState): 'success' | 'danger' | 'info' {
  switch (state) {
    case 'Normal':
      return 'success';
    case 'Alert':
      return 'danger';
    default:
      return 'info';
  }
}

function formatMetric(value?: number | null, unit = ''): string {
  return value === null || value === undefined ? '未知' : `${value}${unit}`;
}

function severityTagType(severity: SuggestionSeverity): 'info' | 'warning' | 'danger' {
  switch (severity) {
    case 'Critical':
      return 'danger';
    case 'Warning':
      return 'warning';
    default:
      return 'info';
  }
}

function severityLabel(severity: SuggestionSeverity): string {
  switch (severity) {
    case 'Critical':
      return '紧急';
    case 'Warning':
      return '注意';
    default:
      return '提示';
  }
}

async function dismissSuggestion(suggestion: Suggestion): Promise<void> {
  try {
    await suggestionsApi.dismiss(homeId.value, suggestion.id);
    suggestions.value = suggestions.value.filter((item) => item.id !== suggestion.id);
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

function formatTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }

  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

async function loadState(): Promise<void> {
  stateLoading.value = true;

  try {
    if (!homeId.value) {
      const home = await getHome();
      homeId.value = home.id;
    }

    const [status, env, suggestionList] = await Promise.all([
      homeStateApi.status(homeId.value),
      homeStateApi.environment(homeId.value),
      suggestionsApi.list(homeId.value)
    ]);

    homeStatus.value = status;
    environment.value = env;
    suggestions.value = suggestionList;
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    stateLoading.value = false;
  }
}

onMounted(() => {
  void store.refresh();
  void loadState();
});
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>首页仪表盘</h2>
        <p>家庭快照、环境数据、服务健康与设备适配器连通性</p>
      </div>
      <el-button :loading="store.loading || stateLoading" @click="store.refresh(); loadState()">
        刷新
      </el-button>
    </header>

    <el-alert
      v-if="store.error"
      class="page-section"
      type="error"
      show-icon
      :closable="false"
      :title="store.error"
    >
      <template #default>
        <span v-if="store.correlationId" class="page-meta">
          关联 ID：{{ store.correlationId }}
        </span>
      </template>
    </el-alert>

    <el-card class="page-section" shadow="never">
      <template #header>
        <div class="scene-header">
          <span>家庭状态</span>
          <el-tag v-if="homeStatus?.fromCache" type="info" effect="plain" size="small">缓存</el-tag>
        </div>
      </template>

      <el-descriptions :column="3" border>
        <el-descriptions-item label="在家状态">
          <el-tag :type="occupancyTagType(homeStatus?.occupancy)" effect="plain">
            {{ occupancyLabel(homeStatus?.occupancy) }}
          </el-tag>
        </el-descriptions-item>
        <el-descriptions-item label="昼夜">
          <el-tag :type="homeStatus?.isNight ? 'info' : 'warning'" effect="plain">
            {{ homeStatus ? (homeStatus.isNight ? '夜间' : '白天') : '未知' }}
          </el-tag>
        </el-descriptions-item>
        <el-descriptions-item label="门锁">
          <el-tag :type="lockTagType(homeStatus?.frontDoorLock)" effect="plain">
            {{ lockLabel(homeStatus?.frontDoorLock) }}
          </el-tag>
        </el-descriptions-item>
        <el-descriptions-item label="燃气">
          <el-tag :type="gasTagType(homeStatus?.gas)" effect="plain">
            {{ gasLabel(homeStatus?.gas) }}
          </el-tag>
        </el-descriptions-item>
        <el-descriptions-item label="灯光">
          {{ homeStatus ? `${homeStatus.lightsOn} / ${homeStatus.lightsTotal} 开` : '未知' }}
        </el-descriptions-item>
        <el-descriptions-item label="设备在线">
          {{ homeStatus ? `${homeStatus.devicesOnline} / ${homeStatus.devicesTotal}` : '未知' }}
        </el-descriptions-item>
        <el-descriptions-item label="室内温度">
          {{ formatMetric(environment?.indoorTemperature, ' ℃') }}
        </el-descriptions-item>
        <el-descriptions-item label="室内湿度">
          {{ formatMetric(environment?.indoorHumidity, ' %') }}
        </el-descriptions-item>
        <el-descriptions-item label="室外温度">
          {{ formatMetric(environment?.outdoorTemperature, ' ℃') }}
        </el-descriptions-item>
        <el-descriptions-item label="光照">
          {{ formatMetric(environment?.illuminance, ' lx') }}
        </el-descriptions-item>
        <el-descriptions-item label="生成时间">
          {{ formatTime(homeStatus?.generatedAt) }}
        </el-descriptions-item>
      </el-descriptions>
    </el-card>

    <el-card class="page-section" shadow="never">
      <template #header>
        <div class="scene-header">
          <span>主动建议</span>
          <el-tag type="info" effect="plain" size="small">{{ suggestions.length }} 条</el-tag>
        </div>
      </template>

      <el-empty v-if="!suggestions.length" description="暂无需要处理的事项" :image-size="60" />

      <div v-for="suggestion in suggestions" :key="suggestion.id" class="suggestion">
        <div class="suggestion__header">
          <el-tag :type="severityTagType(suggestion.severity)" effect="plain" size="small">
            {{ severityLabel(suggestion.severity) }}
          </el-tag>
          <strong>{{ suggestion.title }}</strong>
          <span class="page-meta">{{ suggestion.category }}</span>
          <div class="spacer" />
          <el-button size="small" text @click="dismissSuggestion(suggestion)">忽略</el-button>
        </div>
        <div class="suggestion__reason">{{ suggestion.reason }}</div>
        <div class="suggestion__evidence">
          <el-tag
            v-for="evidence in suggestion.evidence"
            :key="evidence"
            size="small"
            effect="plain"
            type="info"
          >
            {{ evidence }}
          </el-tag>
        </div>
        <div class="suggestion__action">建议：{{ suggestion.action }}</div>
      </div>
    </el-card>

    <el-card class="page-section" shadow="never">
      <template #header>房间快照</template>
      <el-table :data="homeStatus?.rooms ?? []" :loading="stateLoading" empty-text="暂无房间数据">
        <el-table-column prop="name" label="房间" min-width="120" />
        <el-table-column label="占用" width="100">
          <template #default="{ row }">
            <el-tag :type="occupancyTagType(row.occupancy)" effect="plain">
              {{ occupancyLabel(row.occupancy) }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="灯光" width="100">
          <template #default="{ row }">{{ row.lightsOn }} / {{ row.lightsTotal }}</template>
        </el-table-column>
        <el-table-column label="设备" width="100">
          <template #default="{ row }">{{ row.devicesOnline }} / {{ row.devicesTotal }}</template>
        </el-table-column>
        <el-table-column label="温度" width="100">
          <template #default="{ row }">{{ formatMetric(row.temperature, ' ℃') }}</template>
        </el-table-column>
        <el-table-column label="湿度" width="100">
          <template #default="{ row }">{{ formatMetric(row.humidity, ' %') }}</template>
        </el-table-column>
        <el-table-column label="光照" width="110">
          <template #default="{ row }">{{ formatMetric(row.illuminance, ' lx') }}</template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-row :gutter="16" class="page-section">
      <el-col :xs="24" :md="12">
        <el-card shadow="never">
          <template #header>API 服务</template>
          <el-descriptions :column="1" border>
            <el-descriptions-item label="存活状态">
              <el-tag :type="liveOk ? 'success' : 'danger'">
                {{ store.live?.status ?? '未知' }}
              </el-tag>
            </el-descriptions-item>
            <el-descriptions-item label="检查时间">
              {{ formatTime(store.live?.utc) }}
            </el-descriptions-item>
          </el-descriptions>
        </el-card>
      </el-col>

      <el-col :xs="24" :md="12">
        <el-card shadow="never">
          <template #header>数据库</template>
          <el-descriptions :column="1" border>
            <el-descriptions-item label="就绪状态">
              <el-tag :type="readyOk ? 'success' : 'danger'">
                {{ store.ready?.status ?? '未知' }}
              </el-tag>
            </el-descriptions-item>
            <el-descriptions-item label="检查时间">
              {{ formatTime(store.ready?.utc) }}
            </el-descriptions-item>
          </el-descriptions>
        </el-card>
      </el-col>
    </el-row>

    <el-card class="page-section" shadow="never">
      <template #header>设备适配器</template>
      <el-table :data="store.adapters" empty-text="暂无适配器">
        <el-table-column prop="adapterKey" label="适配器" min-width="140" />
        <el-table-column label="状态" width="140">
          <template #default="{ row }">
            <el-tag :type="adapterTagType(row.status)">
              {{ row.status }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="message" label="说明" min-width="220" show-overflow-tooltip />
        <el-table-column label="检查时间" min-width="180">
          <template #default="{ row }">
            {{ formatTime(row.checkedAt) }}
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card shadow="never">
      <template #header>开发进度</template>
      <ul class="page-list">
        <li>Phase 1：基础平台、数据库、日志与异常处理已就绪。</li>
        <li>Phase 2：DeepSeek 对话与工具调用已接入。</li>
        <li>Phase 3：虚拟设备、设备控制中枢与 Home Assistant 集成。</li>
        <li>Phase 4：场景与确定性自动化引擎已闭环。</li>
        <li>Phase 5：家庭状态聚合与环境视图（当前阶段）。</li>
      </ul>
    </el-card>
  </div>
</template>

<style scoped>
.suggestion {
  padding: 10px 0;
  border-bottom: 1px solid #f0f2f5;
}

.suggestion:last-child {
  border-bottom: none;
}

.suggestion__header {
  display: flex;
  align-items: center;
  gap: 8px;
}

.suggestion__reason {
  margin-top: 6px;
  color: #606266;
}

.suggestion__evidence {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 8px;
}

.suggestion__action {
  margin-top: 8px;
  color: #909399;
  font-size: 13px;
}
</style>
