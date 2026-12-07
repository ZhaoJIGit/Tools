<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue';
import { ElMessage, ElMessageBox } from 'element-plus';
import { getHome, type HomeSummary } from '@/api/chat';
import {
  memoryApi,
  membersApi,
  preferencesApi,
  type MemberInput,
  type MemberRole,
  type MemberSummary,
  type MemoryRecord,
  type PreferenceRecord,
  type PreferenceSource
} from '@/api/household';

interface PreferenceForm {
  memberId: string;
  key: string;
  valueText: string;
  source: PreferenceSource;
  confidence: number;
}

interface MemoryForm {
  memberId: string;
  fact: string;
  tagsText: string;
  confidence: number;
}

const home = ref<HomeSummary | null>(null);
const homeId = ref('');
const members = ref<MemberSummary[]>([]);
const preferences = ref<PreferenceRecord[]>([]);
const memories = ref<MemoryRecord[]>([]);
const loading = ref(false);
const memoryQuery = ref('');

const memberDialog = ref(false);
const memberSaving = ref(false);
const memberEditingId = ref('');
const memberForm = reactive<MemberInput>(emptyMember());

const preferenceDialog = ref(false);
const preferenceSaving = ref(false);
const preferenceForm = reactive<PreferenceForm>(emptyPreference());

const memoryDialog = ref(false);
const memorySaving = ref(false);
const memoryForm = reactive<MemoryForm>(emptyMemory());

const memberOptions = computed(() => members.value.filter((member) => member.isActive));

onMounted(() => {
  void load();
});

function emptyMember(): MemberInput {
  return { displayName: '', role: 'Member', isActive: true };
}

function emptyPreference(): PreferenceForm {
  return { memberId: '', key: 'temperature', valueText: '26', source: 'Explicit', confidence: 1 };
}

function emptyMemory(): MemoryForm {
  return { memberId: '', fact: '', tagsText: '', confidence: 1 };
}

async function load(): Promise<void> {
  loading.value = true;

  try {
    if (!homeId.value) {
      const current = await getHome();
      home.value = current;
      homeId.value = current.id;
    }

    const [memberList, preferenceList, memoryList] = await Promise.all([
      membersApi.list(homeId.value, true),
      preferencesApi.list(homeId.value),
      memoryApi.list(homeId.value)
    ]);

    members.value = memberList;
    preferences.value = preferenceList;
    memories.value = memoryList;
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    loading.value = false;
  }
}

async function loadMemory(): Promise<void> {
  try {
    memories.value = await memoryApi.list(homeId.value, undefined, memoryQuery.value || undefined);
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  }
}

function memberName(memberId?: string | null): string {
  if (!memberId) {
    return '家庭共享';
  }

  return members.value.find((member) => member.id === memberId)?.displayName ?? memberId;
}

function roleTagType(role: string): 'success' | 'warning' | 'danger' | 'info' {
  switch (role) {
    case 'Owner':
      return 'danger';
    case 'Member':
      return 'success';
    default:
      return 'info';
  }
}

function sourceTagType(source: string): 'success' | 'warning' | 'info' {
  return source === 'Explicit' ? 'success' : 'warning';
}

function formatTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

function openCreateMember(): void {
  memberEditingId.value = '';
  Object.assign(memberForm, emptyMember());
  memberDialog.value = true;
}

function openEditMember(row: unknown): void {
  const member = row as MemberSummary;
  memberEditingId.value = member.id;
  Object.assign(memberForm, {
    displayName: member.displayName,
    role: member.role as MemberRole,
    isActive: member.isActive
  });
  memberDialog.value = true;
}

async function saveMember(): Promise<void> {
  if (!memberForm.displayName.trim()) {
    ElMessage.warning('成员名称不能为空');
    return;
  }

  memberSaving.value = true;

  try {
    if (memberEditingId.value) {
      await membersApi.update(homeId.value, memberEditingId.value, { ...memberForm });
    } else {
      await membersApi.create(homeId.value, { ...memberForm });
    }

    memberDialog.value = false;
    ElMessage.success('成员已保存');
    await load();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    memberSaving.value = false;
  }
}

async function deactivateMember(row: unknown): Promise<void> {
  const member = row as MemberSummary;

  try {
    await ElMessageBox.confirm(`停用成员「${member.displayName}」？`, '确认', { type: 'warning' });
    await membersApi.deactivate(homeId.value, member.id);
    ElMessage.success('已停用');
    await load();
  } catch (cause) {
    if (cause !== 'cancel') {
      ElMessage.error(cause instanceof Error ? cause.message : String(cause));
    }
  }
}

function openPreference(): void {
  Object.assign(preferenceForm, emptyPreference());
  preferenceDialog.value = true;
}

async function savePreference(): Promise<void> {
  if (!preferenceForm.key.trim()) {
    ElMessage.warning('偏好键不能为空');
    return;
  }

  preferenceSaving.value = true;

  try {
    let value: unknown;

    try {
      value = JSON.parse(preferenceForm.valueText.trim() || 'null');
    } catch {
      throw new Error('偏好值必须是合法 JSON（例如 26、"warm" 或 {"value":26}）');
    }

    await preferencesApi.upsert(homeId.value, {
      memberId: preferenceForm.memberId || null,
      key: preferenceForm.key.trim(),
      value,
      source: preferenceForm.source,
      confidence: preferenceForm.confidence
    });

    preferenceDialog.value = false;
    ElMessage.success('偏好已保存');
    preferences.value = await preferencesApi.list(homeId.value);
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    preferenceSaving.value = false;
  }
}

async function removePreference(row: unknown): Promise<void> {
  const preference = row as PreferenceRecord;

  try {
    await ElMessageBox.confirm(`删除偏好「${preference.key}」？`, '确认', { type: 'warning' });
    await preferencesApi.remove(homeId.value, preference.key, preference.memberId ?? undefined);
    preferences.value = await preferencesApi.list(homeId.value);
  } catch (cause) {
    if (cause !== 'cancel') {
      ElMessage.error(cause instanceof Error ? cause.message : String(cause));
    }
  }
}

function openMemory(): void {
  Object.assign(memoryForm, emptyMemory());
  memoryDialog.value = true;
}

async function saveMemory(): Promise<void> {
  if (!memoryForm.fact.trim()) {
    ElMessage.warning('记忆内容不能为空');
    return;
  }

  memorySaving.value = true;

  try {
    await memoryApi.create(homeId.value, {
      memberId: memoryForm.memberId || null,
      fact: memoryForm.fact.trim(),
      tags: memoryForm.tagsText
        .split(/[,，]/)
        .map((tag) => tag.trim())
        .filter(Boolean),
      confidence: memoryForm.confidence
    });

    memoryDialog.value = false;
    ElMessage.success('记忆已保存');
    await loadMemory();
  } catch (cause) {
    ElMessage.error(cause instanceof Error ? cause.message : String(cause));
  } finally {
    memorySaving.value = false;
  }
}

async function removeMemory(row: unknown): Promise<void> {
  const memory = row as MemoryRecord;

  try {
    await ElMessageBox.confirm(`删除记忆「${memory.fact}」？`, '确认', { type: 'warning' });
    await memoryApi.remove(homeId.value, memory.id);
    await loadMemory();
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
        <h2>家庭管理</h2>
        <p>成员、显式偏好与长期记忆；推断型偏好只记录，不参与决策</p>
      </div>
      <el-button :loading="loading" @click="load">刷新</el-button>
    </header>

    <el-card class="page-section" shadow="never">
      <template #header>家庭信息</template>
      <el-descriptions :column="3" border>
        <el-descriptions-item label="名称">{{ home?.name ?? '—' }}</el-descriptions-item>
        <el-descriptions-item label="时区">{{ home?.timeZone ?? '—' }}</el-descriptions-item>
        <el-descriptions-item label="房间数">{{ home?.roomCount ?? 0 }}</el-descriptions-item>
      </el-descriptions>
    </el-card>

    <el-card class="page-section" shadow="never">
      <template #header>
        <div class="scene-header">
          <span>家庭成员</span>
          <el-button size="small" type="primary" @click="openCreateMember">新增成员</el-button>
        </div>
      </template>

      <el-table :data="members" :loading="loading" empty-text="暂无成员">
        <el-table-column prop="displayName" label="名称" min-width="140" />
        <el-table-column label="角色" width="120">
          <template #default="{ row }">
            <el-tag :type="roleTagType(row.role)" effect="plain">{{ row.role }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag :type="row.isActive ? 'success' : 'info'" effect="plain">
              {{ row.isActive ? '启用' : '停用' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="180" fixed="right">
          <template #default="{ row }">
            <el-button size="small" @click="openEditMember(row)">编辑</el-button>
            <el-button
              size="small"
              type="danger"
              plain
              :disabled="!row.isActive"
              @click="deactivateMember(row)"
            >
              停用
            </el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card class="page-section" shadow="never">
      <template #header>
        <div class="scene-header">
          <span>用户偏好</span>
          <el-button size="small" type="primary" @click="openPreference">新增 / 更新偏好</el-button>
        </div>
      </template>

      <el-alert
        class="page-section"
        type="info"
        show-icon
        :closable="false"
        title="只有 Explicit 偏好会注入系统提示并参与决策；Inferred 仅记录。"
      />

      <el-table :data="preferences" :loading="loading" empty-text="暂无偏好">
        <el-table-column prop="key" label="键" min-width="140" />
        <el-table-column label="值" min-width="180">
          <template #default="{ row }"><span class="mono">{{ row.valueJson }}</span></template>
        </el-table-column>
        <el-table-column label="成员" width="140">
          <template #default="{ row }">{{ memberName(row.memberId) }}</template>
        </el-table-column>
        <el-table-column label="来源" width="110">
          <template #default="{ row }">
            <el-tag :type="sourceTagType(row.source)" effect="plain">{{ row.source }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="置信度" width="100">
          <template #default="{ row }">
            {{ row.confidence === null || row.confidence === undefined ? '—' : `${Math.round(row.confidence * 100)}%` }}
          </template>
        </el-table-column>
        <el-table-column label="操作" width="100" fixed="right">
          <template #default="{ row }">
            <el-button size="small" type="danger" plain @click="removePreference(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-card shadow="never">
      <template #header>
        <div class="scene-header">
          <span>长期记忆</span>
          <div class="page-actions">
            <el-input
              v-model="memoryQuery"
              placeholder="搜索记忆"
              clearable
              style="width: 200px"
              @keyup.enter="loadMemory"
            />
            <el-button size="small" @click="loadMemory">搜索</el-button>
            <el-button size="small" type="primary" @click="openMemory">新增记忆</el-button>
          </div>
        </div>
      </template>

      <el-table :data="memories" :loading="loading" empty-text="暂无记忆">
        <el-table-column prop="fact" label="内容" min-width="240" show-overflow-tooltip />
        <el-table-column label="标签" width="160">
          <template #default="{ row }">
            <el-tag v-for="tag in row.tags" :key="tag" size="small" effect="plain" class="memory-tag">
              {{ tag }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="成员" width="140">
          <template #default="{ row }">{{ memberName(row.memberId) }}</template>
        </el-table-column>
        <el-table-column label="置信度" width="100">
          <template #default="{ row }">{{ Math.round(row.confidence * 100) }}%</template>
        </el-table-column>
        <el-table-column label="来源" width="110">
          <template #default="{ row }">
            {{ row.sourceConversationId ? '会话' : '手动' }}
          </template>
        </el-table-column>
        <el-table-column label="创建时间" width="180">
          <template #default="{ row }">{{ formatTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column label="操作" width="100" fixed="right">
          <template #default="{ row }">
            <el-button size="small" type="danger" plain @click="removeMemory(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-dialog v-model="memberDialog" :title="memberEditingId ? '编辑成员' : '新增成员'" width="460px">
      <el-form label-width="90px">
        <el-form-item label="名称">
          <el-input v-model="memberForm.displayName" maxlength="64" />
        </el-form-item>
        <el-form-item label="角色">
          <el-select v-model="memberForm.role" style="width: 100%">
            <el-option label="Owner" value="Owner" />
            <el-option label="Member" value="Member" />
            <el-option label="Guest" value="Guest" />
          </el-select>
        </el-form-item>
        <el-form-item label="启用">
          <el-switch v-model="memberForm.isActive" />
        </el-form-item>
      </el-form>

      <template #footer>
        <el-button @click="memberDialog = false">取消</el-button>
        <el-button type="primary" :loading="memberSaving" @click="saveMember">保存</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="preferenceDialog" title="新增 / 更新偏好" width="520px">
      <el-form label-width="90px">
        <el-form-item label="成员">
          <el-select v-model="preferenceForm.memberId" clearable placeholder="家庭共享" style="width: 100%">
            <el-option
              v-for="member in memberOptions"
              :key="member.id"
              :label="member.displayName"
              :value="member.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item label="键">
          <el-input v-model="preferenceForm.key" placeholder="temperature" maxlength="64" />
        </el-form-item>
        <el-form-item label="值 (JSON)">
          <el-input
            v-model="preferenceForm.valueText"
            type="textarea"
            :autosize="{ minRows: 2, maxRows: 5 }"
            placeholder='26 / "warm" / {"value":26}'
          />
        </el-form-item>
        <el-form-item label="来源">
          <el-select v-model="preferenceForm.source" style="width: 100%">
            <el-option label="Explicit（参与决策）" value="Explicit" />
            <el-option label="Inferred（仅记录）" value="Inferred" />
          </el-select>
        </el-form-item>
        <el-form-item label="置信度">
          <el-input-number v-model="preferenceForm.confidence" :min="0" :max="1" :step="0.1" />
        </el-form-item>
      </el-form>

      <template #footer>
        <el-button @click="preferenceDialog = false">取消</el-button>
        <el-button type="primary" :loading="preferenceSaving" @click="savePreference">保存</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="memoryDialog" title="新增记忆" width="520px">
      <el-form label-width="90px">
        <el-form-item label="成员">
          <el-select v-model="memoryForm.memberId" clearable placeholder="家庭共享" style="width: 100%">
            <el-option
              v-for="member in memberOptions"
              :key="member.id"
              :label="member.displayName"
              :value="member.id"
            />
          </el-select>
        </el-form-item>
        <el-form-item label="内容">
          <el-input
            v-model="memoryForm.fact"
            type="textarea"
            :autosize="{ minRows: 2, maxRows: 4 }"
            maxlength="500"
            show-word-limit
          />
        </el-form-item>
        <el-form-item label="标签">
          <el-input v-model="memoryForm.tagsText" placeholder="逗号分隔，如：偏好,灯光" />
        </el-form-item>
        <el-form-item label="置信度">
          <el-input-number v-model="memoryForm.confidence" :min="0" :max="1" :step="0.1" />
        </el-form-item>
      </el-form>

      <template #footer>
        <el-button @click="memoryDialog = false">取消</el-button>
        <el-button type="primary" :loading="memorySaving" @click="saveMemory">保存</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.memory-tag {
  margin-right: 4px;
}
</style>
