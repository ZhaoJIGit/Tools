# 数据库设计（DATABASE_DESIGN）

> 数据库：SQLite（开发与初期部署），通过 EF Core 10 访问；设计上避免 SQLite 专有特性，便于后续迁移 PostgreSQL。
> 约定：主键 `Guid`（SQLite TEXT）、时间 `DateTimeOffset`/UTC、JSON 字段用 TEXT 存储、金额/度量统一单位（温度 ℃、亮度/位置/音量 0–100、色温 K）。
>
> 实现说明：SQLite 对 `decimal` 的支持有限（比较/排序需转换），因此模型中的温度参数与置信度统一使用 `double`。

## 1. 设计原则

1. **配置与运行时状态分离**：设备、场景、规则、模型配置是持久配置；设备实时状态以内存 `IDeviceStateStore` 为准，数据库只保存快照用于重启恢复与审计。
2. **JSON 用于「结构不固定」的领域**：规则触发/条件/动作、设备能力清单、执行结果、工具参数与结果。
3. **显式版本列**：可编辑聚合根（Device、Scene、Automation、AiModelConfig）带 `Version`，用于乐观并发；冲突返回 `409 Conflict`。
4. **不物理删除审计数据**：设备、场景、自动化改为软删除（`IsDeleted`/`DeletedAt`）或保留审计记录，避免历史执行记录悬挂。
5. **审计可检索**：按时间、设备、会话、关联 ID 建索引；保留策略见 §9。
6. **禁止存密钥明文**：模型 API Key 仅存密文（DataProtection）或只存环境变量名。

## 2. 实体关系概览

```
Homes 1─* Rooms 1─* Devices 1─1 DeviceStates
  │                   │
  │                   └─* DeviceCommandAudits
  ├─* Members
  ├─* Scenes 1─* SceneActions
  ├─* Automations 1─* AutomationRuns
  │        └─* ScheduledJobs
  ├─* Conversations 1─* ChatMessages
  │        └─* ToolInvocations
  ├─* UserPreferences
  ├─* MemoryFacts
  └─* AuditEvents

AiModelConfigs / SystemSettings：全局配置，不隶属某个家庭（为未来多家庭预留 HomeId? 可空）
```

## 3. 表定义

### 3.1 Homes（家庭）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| Name | string(100) | required | |
| TimeZone | string(64) | required | IANA，如 `Asia/Shanghai` |
| CreatedAt / UpdatedAt | DateTimeOffset | required | UTC |
| Version | int | concurrency | |

索引：`UX_Homes_Name`。

### 3.2 Rooms（房间）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | FK → Homes，Cascade |
| Name | string(64) | required |
| Floor | int | default 0 |
| SortOrder | int | default 0 |
| CreatedAt | DateTimeOffset | required |

索引：`UX_Rooms_HomeId_Name`（唯一）；`IX_Rooms_HomeId_SortOrder`。

### 3.3 Members（家庭成员，Phase 5 启用）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | FK |
| DisplayName | string(64) | required |
| Role | string(32) | `Owner/Member/Guest` |
| IsActive | bool | default true |
| CreatedAt | DateTimeOffset | |

索引：`IX_Members_HomeId`。

### 3.4 Devices（设备）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | 系统设备 ID（AI 与业务唯一引用） |
| HomeId | Guid | FK | |
| RoomId | Guid? | FK，SetNull | 允许未分配房间 |
| Name | string(100) | required | 用户可见名称 |
| DeviceType | string(32) | required | `Light/Outlet/Climate/Cover/Radar/Tv/Lock/Sensor/Hood/Stove/BathHeater/MediaPlayer` |
| Brand | string(64) | | 可空 |
| AdapterKey | string(32) | required | `virtual` / `homeassistant` |
| ExternalId | string(128) | required | 虚拟 ID 或 HA `entity_id` |
| Enabled | bool | default true | 禁用的设备不参与自动化 |
| Online | bool | default false | 快照，权威值在内存 |
| CapabilitiesJson | TEXT | required | `CapabilityValue[]` 元数据（可写能力、范围、单位） |
| AttributesJson | TEXT | | 品牌/型号/HA 区域/`role`（`wall_switch`、`light_fixture`）/`hidden`/`primary` 等附加属性 |
| LastSeenAt | DateTimeOffset? | | |
| CreatedAt / UpdatedAt | DateTimeOffset | | |
| Version | int | concurrency | |
| IsDeleted | bool | default false | 软删除 |

索引：
- `UX_Devices_HomeId_AdapterKey_ExternalId`（唯一，适配器发现幂等的基础；**过滤条件 `IsDeleted = 0`**，否则软删除后无法重新发现同一实体）
- `IX_Devices_HomeId_RoomId`
- `IX_Devices_DeviceType_Online`

> SQLite 语法：`CREATE UNIQUE INDEX ... WHERE "IsDeleted" = 0`；EF Core 用 `HasFilter("\"IsDeleted\" = 0")`。迁移到 PostgreSQL 时改为部分索引（语法兼容）。

### 3.5 DeviceStates（设备状态快照）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| DeviceId | Guid | PK, FK → Devices Cascade | 一个设备一行 |
| Online | bool | required | |
| StateJson | TEXT | required | `{ "power": "on", "brightness": 80, ... }`，键为能力名 |
| Source | string(16) | required | `virtual/ha/reported/restored` |
| UpdatedAt | DateTimeOffset | required | |
| Version | int | concurrency | 乐观并发，事件乱序保护 |

写入策略：内存每收到一次状态变更标记 dirty，后台 `StatePersistenceService` 每 500ms 或变更数 ≥ 50 时批量 upsert；重启时加载并标记 `restored`，在适配器首次同步前视为 `Stale`。

索引：`IX_DeviceStates_UpdatedAt`（清理/诊断用）。

### 3.6 Scenes（场景）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | FK |
| Name | string(64) | required |
| Description | string(256) | |
| Icon | string(64) | Element Plus 图标名 |
| IsBuiltIn | bool | 内置场景标记（可编辑但不可删除） |
| Enabled | bool | |
| SortOrder | int | |
| CreatedAt / UpdatedAt | DateTimeOffset | |
| Version | int | concurrency |
| IsDeleted / DeletedAt | bool / DateTimeOffset? | 软删除；内置场景不可删 |

索引：`UX_Scenes_HomeId_Name`（过滤 `IsDeleted = 0`）；`IX_Scenes_HomeId_SortOrder`。

### 3.7 SceneActions（场景动作）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| SceneId | Guid | FK Cascade | |
| StepOrder | int | required | 执行阶段，组间串行 |
| DeviceId | Guid? | FK SetNull | 设备被删除时置空 |
| CommandJson | TEXT | required | `{ capability, action, parameters }` |
| DelayMs | int | default 0 | 阶段前延迟 |
| ContinueOnError | bool | default true | |
| ConditionJson | TEXT? | | 可选执行条件 |

索引：`IX_SceneActions_SceneId_StepOrder`。

### 3.8 Automations（自动化规则）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | FK |
| Name | string(100) | required |
| Description | string(500) | |
| Enabled | bool | default true |
| Priority | int | 0–100，默认 50 |
| TriggerJson | TEXT | required，见 AUTOMATION_DESIGN |
| ConditionsJson | TEXT? | 条件树；空表示恒真 |
| ActionsJson | TEXT | required，动作数组 |
| ContinueOnError | bool | default false |
| CooldownSeconds | int | default 0 |
| MaxRunsPerHour | int? | 熔断保护 |
| CreatedAt / UpdatedAt | DateTimeOffset | |
| Version | int | concurrency |
| IsDeleted / DeletedAt | bool / DateTimeOffset? | 软删除，保证历史执行记录不悬挂 |

索引：`UX_Automations_HomeId_Name`（过滤 `IsDeleted = 0`）；`IX_Automations_HomeId_Enabled`。

### 3.9 AutomationRuns（执行记录）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| AutomationId | Guid | FK Restrict | 规则删除后仍保留历史 |
| TriggeredAt | DateTimeOffset | required | |
| FinishedAt | DateTimeOffset? | | |
| Status | string(16) | | `Running/Succeeded/PartiallyFailed/Failed/Skipped` |
| TriggerSnapshotJson | TEXT | | 触发事件摘要 |
| ConditionResultJson | TEXT? | | 各条件求值结果 |
| ActionResultJson | TEXT? | | 逐动作状态 |
| SkipReason | string(128)? | | 冷却/冲突/条件不满足 |
| CorrelationId | string(64) | | 关联到日志 |
| DurationMs | int? | | |

索引：`IX_AutomationRuns_AutomationId_TriggeredAt DESC`；`IX_AutomationRuns_Status_TriggeredAt`。

### 3.10 ScheduledJobs（延时任务）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| HomeId | Guid | | |
| SourceType | string(16) | | `automation/scene` |
| SourceId | Guid | | |
| RunAt | DateTimeOffset | required | |
| PayloadJson | TEXT | required | 待执行动作或续跑上下文 |
| Status | string(16) | | `Pending/Claimed/Done/Failed/Cancelled` |
| Attempts | int | default 0 | |
| LastError | string(500)? | | |
| CreatedAt | DateTimeOffset | | |

索引：`IX_ScheduledJobs_Status_RunAt`。启动时把 `Claimed` 重置为 `Pending`（避免崩溃后卡死）。

### 3.11 Conversations（会话）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | |
| MemberId | Guid? | 当前单用户可空 |
| Title | string(100) | 首条消息生成 |
| ModelConfigId | Guid? | 使用中的模型配置快照引用 |
| MessageCount | int | |
| Summary | string(2000)? | 滚动摘要 |
| SummarizedThroughSeq | int | 已摘要到的消息序号 |
| CreatedAt / UpdatedAt | DateTimeOffset | |

索引：`IX_Conversations_HomeId_UpdatedAt DESC`。

### 3.12 ChatMessages（对话消息）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| ConversationId | Guid | FK Cascade | |
| Seq | int | required | 会话内自增，唯一 |
| Role | string(16) | | `system/user/assistant/tool` |
| Content | TEXT | | 文本内容 |
| ReasoningContent | TEXT? | | 思考内容，仅审计，不回传模型 |
| ToolCallsJson | TEXT? | | assistant 请求的工具调用列表 |
| ToolCallId | string(64)? | | tool 消息对应 ID |
| ModelName | string(64)? | | |
| PromptTokens / CompletionTokens | int? | | |
| CreatedAt | DateTimeOffset | | |

索引：`UX_ChatMessages_ConversationId_Seq`；`IX_ChatMessages_CreatedAt`。

### 3.13 ToolInvocations（工具调用记录）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| ConversationId | Guid? | 自动化/系统调用可空 |
| ChatMessageId | Guid? | 关联 assistant 消息 |
| ToolCallId | string(64) | 模型返回的调用 ID |
| ToolName | string(64) | |
| ArgumentsJson | TEXT | 原始参数（脱敏后） |
| ResultJson | TEXT | 结果（截断至 8KB） |
| Status | string(16) | `Succeeded/Failed/Rejected/Timeout` |
| ErrorCode | string(64)? | |
| DurationMs | int | |
| CorrelationId | string(64) | |
| CreatedAt | DateTimeOffset | |

索引：`IX_ToolInvocations_ConversationId_CreatedAt`；`IX_ToolInvocations_ToolName_Status`。

### 3.14 DeviceCommandAudits（设备命令审计）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| HomeId | Guid | | |
| DeviceId | Guid | FK Restrict | 保留历史 |
| CommandId | Guid | | 幂等键/命令 ID |
| Capability | string(32) | | |
| Action | string(32) | | |
| ParametersJson | TEXT | | 规范化参数 |
| ActorType | string(16) | | `Ai/User/Automation/Scene/System` |
| ActorId | string(64)? | | 会话/规则/场景 ID |
| Status | string(16) | | `Succeeded/Unverified/Failed/Rejected/Timeout/Offline` |
| ErrorCode | string(64)? | | |
| StartedAt / FinishedAt | DateTimeOffset | | |
| DurationMs | int | | |
| CorrelationId | string(64) | | |

索引：`IX_DeviceCommandAudits_DeviceId_StartedAt DESC`；`IX_DeviceCommandAudits_Status_StartedAt`。

### 3.15 AiModelConfigs（模型配置）

| 列 | 类型 | 约束 | 说明 |
| --- | --- | --- | --- |
| Id | Guid | PK | |
| Name | string(64) | unique | 展示名 |
| ProviderKey | string(32) | required | `deepseek/openai-compatible/fake` |
| BaseUrl | string(256) | required | 默认 `https://api.deepseek.com` |
| Model | string(64) | required | 如 `deepseek-flash` |
| ApiKeyEnvVar | string(64)? | | 推荐方式 |
| ApiKeyCiphertext | TEXT? | | DataProtection 密文，二选一 |
| Temperature | double? | | 0–2 |
| MaxTokens | int? | | |
| ThinkingMode | string(16) | | `disabled/enabled/auto` |
| ReasoningEffort | string(8)? | | `low/high/max` |
| SupportsTools | bool | | 能力声明 |
| IsDefault | bool | | 仅一个默认 |
| Enabled | bool | | |
| ExtraParamsJson | TEXT? | | 供应商专用参数（白名单） |
| CreatedAt / UpdatedAt | DateTimeOffset | |
| Version | int | |

索引：`UX_AiModelConfigs_Name`；`IX_AiModelConfigs_IsDefault`。

### 3.16 UserPreferences（用户偏好）

| 列 | 类型 | 约束 |
| --- | --- | --- |
| Id | Guid | PK |
| HomeId | Guid | |
| MemberId | Guid? | 空表示家庭默认 |
| Key | string(64) | 如 `climate.target_temperature` |
| ValueJson | TEXT | |
| Source | string(16) | `explicit/inferred` |
| Confidence | double? | 学习型偏好使用 |
| UpdatedAt | DateTimeOffset | |

索引：`UX_UserPreferences_HomeId_MemberId_Key`。

### 3.17 MemoryFacts（家庭记忆，Phase 5）

| 列 | 类型 | 说明 |
| --- | --- | --- |
| Id | Guid PK | |
| HomeId | Guid | |
| MemberId | Guid? | |
| Fact | string(500) | 自然语言事实 |
| TagsJson | TEXT? | 检索标签 |
| Confidence | double | 0–1 |
| SourceConversationId | Guid? | 来源 |
| CreatedAt / LastUsedAt | DateTimeOffset | |

索引：`IX_MemoryFacts_HomeId_LastUsedAt`。

### 3.18 SystemSettings（系统设置）

| 列 | 类型 |
| --- | --- |
| Key | string(64) PK |
| ValueJson | TEXT |
| UpdatedAt | DateTimeOffset |

仅存非敏感运行参数（如默认家庭、功能开关）；密钥不放这里。

### 3.19 AuditEvents（配置变更审计）

| 列 | 类型 | 说明 |
| --- | --- | --- |
| Id | Guid PK | |
| Category | string(32) | `home/room/device/scene/automation/model/settings` |
| Action | string(32) | `created/updated/deleted/enabled/disabled` |
| SubjectType / SubjectId | string / Guid | |
| ActorType / ActorId | string / string? | |
| DetailJson | TEXT? | 变更前后差异 |
| CorrelationId | string(64) | |
| CreatedAt | DateTimeOffset | |

索引：`IX_AuditEvents_Category_CreatedAt DESC`；`IX_AuditEvents_SubjectType_SubjectId`。

## 4. 并发与一致性

- `Version` 列为 `int` 并发令牌，更新时 `WHERE Version = @old`；冲突 → `409`，前端提示刷新。
- 设备状态：同一设备事件按 `UpdatedAt` 单调丢弃旧事件；`DeviceStates.Version` 兜底。
- 命令幂等：`IdempotencyCache`（内存，TTL 5s）+ `DeviceCommandAudits.CommandId` 去重查询（仅同 `CommandId`）。
- 场景执行/自动化执行不做分布式事务；以「审计 + 补偿提示」代替回滚，部分失败明确标注。

## 5. 迁移与初始化

- 迁移命令：`dotnet ef migrations add <Name> -p src/HomeAI.Infrastructure -s src/HomeAI.Api`。
- 启动时仅执行 `Migrate()`，禁止 `EnsureDeleted`。
- 种子：
  - 代码种子（`SeedData`，幂等）：1 个家庭、11 个房间、8 个内置场景。
  - 适配器发现：设备由 `IDeviceAdapter.DiscoverAsync` 生成/更新，按 `(HomeId, AdapterKey, ExternalId)` 幂等。
  - 虚拟家庭种子：`VirtualWorldSeeder` 在 `Adapters:Virtual:SeedSampleHome=true` 时执行。
- 演示数据与真实数据隔离：虚拟适配器设备 `AdapterKey='virtual'`，清空虚拟世界只删除该适配器设备。

## 6. 状态恢复语义

| 场景 | 行为 |
| --- | --- |
| 进程启动 | 从 `DeviceStates` 加载，标记 `restored`；适配器首次同步前 UI 显示「恢复值（可能过期）」 |
| 适配器首次全量同步 | 覆盖为权威值，发状态事件 |
| 设备离线 | `Online=false`，保留最后状态并标注 `Stale` |
| 设备删除（软删） | 保留 `DeviceStates` 与审计，列表默认隐藏 |
| 自动化规则变更 | 重新编译并热替换；运行中的执行不中断 |

## 7. 虚拟家庭基准数据

### 7.1 房间（11）

主卧、次卧、第三卧室、客厅、餐厅、厨房、主卫、次卫、阳台、洗衣房、过道。

### 7.2 灯具（10 个逻辑灯）

| 设备名 | 房间 | 能力 |
| --- | --- | --- |
| 主卧主灯 | 主卧 | power, brightness, color_temperature |
| 主卧床头灯 | 主卧 | power, brightness |
| 次卧主灯 | 次卧 | power, brightness, color_temperature |
| 第三卧室主灯 | 第三卧室 | power, brightness |
| 客厅主灯 | 客厅 | power, brightness, color_temperature |
| 客厅氛围灯带 | 客厅 | power, brightness, color |
| 餐厅吊灯 | 餐厅 | power, brightness, color_temperature |
| 厨房灯 | 厨房 | power, brightness |
| 主卫镜前灯 | 主卫 | power, brightness |
| 阳台灯 | 阳台 | power |

> 次卫、洗衣房、过道共 3 个灯具由墙壁开关直接控制（开关即灯），不单独建 Light 实体；对应开关设备在 `AttributesJson` 中标注 `role="light_fixture"`，以便 AI 与场景按「灯」的语义识别。

### 7.3 墙壁开关（15 个）

| # | 名称 | 房间 | 控制关系 | 类型 |
| --- | --- | --- | --- | --- |
| 1 | 客厅主灯开关（门口） | 客厅 | 客厅主灯 | 双控 A |
| 2 | 客厅主灯开关（阳台侧） | 客厅 | 客厅主灯 | 双控 B |
| 3 | 客厅氛围灯开关 | 客厅 | 客厅氛围灯带 | 直控 |
| 4 | 餐厅吊灯开关 | 餐厅 | 餐厅吊灯 | 直控 |
| 5 | 厨房灯开关 | 厨房 | 厨房灯 | 直控 |
| 6 | 主卧主灯开关 | 主卧 | 主卧主灯 | 直控 |
| 7 | 主卧床头开关 | 主卧 | 主卧床头灯 | 直控 |
| 8 | 次卧主灯开关 | 次卧 | 次卧主灯 | 直控 |
| 9 | 第三卧室灯开关 | 第三卧室 | 第三卧室主灯 | 直控 |
| 10 | 主卫灯开关 | 主卫 | 主卫镜前灯 | 直控 |
| 11 | 次卫灯开关 | 次卫 | 次卫灯（开关即灯，无独立灯实体） | 直控 |
| 12 | 过道灯开关 | 过道 | 过道灯（同上） | 双控 A |
| 13 | 过道灯开关（卧室侧） | 过道 | 过道灯 | 双控 B |
| 14 | 阳台灯开关 | 阳台 | 阳台灯 | 直控 |
| 15 | 洗衣房灯开关 | 洗衣房 | 洗衣房灯（同上） | 直控 |

**开关与灯不是一对一**：

- 10 个逻辑灯由 11 个开关控制（客厅主灯为 #1↔#2 双控），Light 与 Switch 分别建实体；AI/场景操作 Light，开关只作为状态源。
- 次卫（#11）、过道（#12↔#13 双控）、洗衣房（#15）共 **3 个灯具没有独立 Light 实体**，对应开关设备标注 `role="light_fixture"`，可按「灯」的语义被控制与查询。
- 物理设备总数 = 10 个逻辑灯 + 15 个墙壁开关 = 25；其中可产生照明效果的控制点 = 13（10 Light + 3 开关型灯具）。
- 墙壁开关默认从 AI 的设备列表隐藏（`hidden=true`），但保留在设备管理与自动化状态源中，避免出现「开灯」与「开开关」两种等价指令。

### 7.4 其他设备

| 类型 | 数量 | 位置 | 能力 |
| --- | --- | --- | --- |
| 空调 Climate | 3 | 客厅、主卧、次卧 | power, target_temperature, hvac_mode, fan_mode |
| 窗帘 Cover | 3 | 客厅、主卧、次卧 | power, position |
| 毫米波雷达 Radar | 3 | 客厅、主卧、主卫 | presence |
| 电视 MediaPlayer | 1 | 客厅 | power, volume, playback |
| 智能门锁 Lock | 1 | 入户门（过道） | lock_state, battery |
| 油烟机 Hood | 1 | 厨房 | power, fan_mode |
| 燃气灶 Stove | 1 | 厨房 | power（默认禁止 AI 操作） |
| 智能浴霸 BathHeater | 2 | 主卫、次卫 | power, fan_mode, target_temperature |
| 温湿度传感器 | 5 | 客厅、主卧、次卧、厨房、阳台 | temperature, humidity |
| 门窗传感器 | 3 | 入户门、主卧窗、阳台门 | door_state |
| 光照传感器 | 2 | 客厅、主卧 | illuminance |
| 烟雾/燃气/水浸 | 3 | 厨房×2、主卫×1 | alarm |

## 8. 常用查询与索引验证

| 查询 | 使用索引 |
| --- | --- |
| 某房间设备列表 | `IX_Devices_HomeId_RoomId` |
| 适配器发现幂等 upsert | `UX_Devices_HomeId_AdapterKey_ExternalId` |
| 设备最近命令 | `IX_DeviceCommandAudits_DeviceId_StartedAt` |
| 会话消息分页 | `UX_ChatMessages_ConversationId_Seq` |
| 自动化最近执行 | `IX_AutomationRuns_AutomationId_TriggeredAt` |
| 待执行延时任务 | `IX_ScheduledJobs_Status_RunAt` |

## 9. 保留与清理

| 数据 | 默认保留 | 清理方式 |
| --- | --- | --- |
| ChatMessages / ToolInvocations | 180 天 | 后台任务按会话批量删除，保留摘要 |
| DeviceCommandAudits | 90 天 | 按 `StartedAt` 分批删除 |
| AutomationRuns | 90 天 | 保留最近 1000 条/规则 |
| AuditEvents | 365 天 | 按年归档（导出 JSON） |
| ScheduledJobs | 完成/失败后 7 天 | 定时清理 |
| DeviceStates | 永久（每设备 1 行） | 设备删除时级联 |

清理任务默认每日 03:00 执行，可在设置中关闭；执行记录写入日志。

## 10. 将来迁移 PostgreSQL 的注意点

- JSON 列改为 `jsonb`，索引可用 GIN（当前不依赖 JSON 内查询）。
- 时间统一 `timestamptz`。
- 并发令牌可直接沿用 `Version`（xmin 亦可，但保持可移植性优先）。
- 分页使用 keyset（按 `CreatedAt, Id`），避免 SQLite 与 PostgreSQL OFFSET 性能差异。
