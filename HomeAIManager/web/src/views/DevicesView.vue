<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { ElMessage } from 'element-plus';
import { getHome } from '@/api/chat';
import {
  listDevices,
  sendCommand,
  type DeviceListItem
} from '@/api/devices';
import { useEventStream, type DeviceStatePayload } from '@/composables/useEventStream';

const homeId = ref('');
const devices = ref<DeviceListItem[]>([]);
const loading = ref(false);
const error = ref('');
const typeFilter = ref('');

const { connected } = useEventStream({
  onDeviceState: (payload: DeviceStatePayload) => {
    const device = devices.value.find((item) => item.id === payload.deviceId);
    if (device) {
      device.online = payload.online;
      device.values = payload.values;
    }
  }
});

const deviceTypes = computed(() =>
  [...new Set(devices.value.map((device) => device.deviceType))].sort()
);

const visibleDevices = computed(() =>
  typeFilter.value
    ? devices.value.filter((device) => device.deviceType === typeFilter.value)
    : devices.value
);

onMounted(() => {
  void load();
});

async function load(): Promise<void> {
  loading.value = true;
  error.value = '';

  try {
    if (!homeId.value) {
      const home = await getHome();
      homeId.value = home.id;
    }

    const response = await listDevices(homeId.value, { limit: 50 });
    devices.value = response.devices;
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : String(cause);
  } finally {
    loading.value = false;
  }
}

async function togglePower(row: unknown): Promise<void> {
  const device = row as DeviceListItem;
  const action = isOn(device) ? 'off' : 'on';

  try {
    const result = await sendCommand(device.id, 'Power', action);

    if (result.observedValues) {
      device.values = result.observedValues;
    }

    if (!result.isSuccess) {
      ElMessage.error(result.errorMessage ?? `命令状态：${result.status}`);
    }
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

function isOn(row: unknown): boolean {
  const device = row as DeviceListItem;
  return String(device.values.Power ?? 'off').toLowerCase() === 'on';
}

function formatValue(value: unknown): string {
  if (value === null || value === undefined) {
    return '—';
  }

  if (typeof value === 'object') {
    return JSON.stringify(value);
  }

  return String(value);
}
</script>

<template>
  <div class="page">
    <header class="page-header">
      <div>
        <h2>设备管理</h2>
        <p>虚拟设备与 Home Assistant 设备的统一视图</p>
      </div>
      <div class="page-actions">
        <el-tag :type="connected ? 'success' : 'info'" effect="plain">
          {{ connected ? '实时连接' : '未连接' }}
        </el-tag>
        <el-select v-model="typeFilter" clearable placeholder="全部类型" style="width: 150px">
          <el-option v-for="type in deviceTypes" :key="type" :label="type" :value="type" />
        </el-select>
        <el-button :loading="loading" @click="load">刷新</el-button>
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

    <el-card shadow="never">
      <el-table :data="visibleDevices" :loading="loading" empty-text="暂无设备">
        <el-table-column prop="name" label="设备" min-width="180" />
        <el-table-column prop="deviceType" label="类型" width="120" />
        <el-table-column label="来源" width="120">
          <template #default="{ row }">
            <el-tag effect="plain" size="small" :type="row.adapterKey === 'virtual' ? 'info' : 'success'">
              {{ row.adapterKey || '未知' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag :type="row.online ? 'success' : 'danger'" effect="plain">
              {{ row.online ? '在线' : '离线' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="当前值" min-width="300">
          <template #default="{ row }">
            <span v-for="(value, key) in row.values" :key="key" class="device-value">
              {{ key }}={{ formatValue(value) }}
            </span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="120" fixed="right">
          <template #default="{ row }">
            <el-button
              v-if="row.capabilities.includes('Power')"
              size="small"
              :type="isOn(row) ? 'warning' : 'primary'"
              :disabled="!row.online"
              @click="togglePower(row)"
            >
              {{ isOn(row) ? '关闭' : '开启' }}
            </el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>
  </div>
</template>
