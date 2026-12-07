# 场景与自动化设计（AUTOMATION_DESIGN）

> 核心原则（来自 AGENTS.md）：自动化必须是**确定性执行系统**，不依赖大模型在线；AI 可以创建/修改规则，但规则的触发与执行只由本模块负责。
> 相关：`ARCHITECTURE.md` §6.3/§6.4、`DEVICE_DESIGN.md` §4/§5。

## 1. 模块划分

```
HomeAI.Automation/
├─ Abstractions/
│  ├─ ISceneService.cs
│  ├─ IAutomationEngine.cs
│  ├─ IAutomationQueryService.cs
│  ├─ IConditionEvaluator.cs
│  ├─ ITriggerMatcher.cs
│  └─ IScheduler.cs
├─ Scenes/
│  ├─ SceneService.cs            # CRUD、权限、内置场景保护
│  ├─ SceneExecutionService.cs   # 场景 → ExecutionPlan → 控制中枢
│  ├─ SceneSeeder.cs
│  └─ SceneExecutionResult.cs
└─ Rules/
   ├─ Models/{AutomationRuleDefinition,TriggerDefinition,ConditionNode,ActionDefinition}.cs
   ├─ Compilation/{RuleCompiler,CompiledRule,RuleValidator}.cs
   ├─ Triggers/{TriggerMatcher,TimeTriggerSource,DeviceStateTriggerSource,SceneTriggerSource}.cs
   ├─ Conditions/{ConditionEvaluator,EvaluationContext}.cs
   ├─ Runtime/{AutomationEngine,ActionExecutor,DebounceTracker,CooldownTracker,ConflictArbiter}.cs
   ├─ Scheduling/{AutomationScheduler,ScheduledJobProcessor}.cs
   └─ Persistence/{IAutomationRepository,IAutomationRunStore,IScheduledJobStore}.cs
```

`HomeAI.Automation` **不引用 `HomeAI.Ai`**（项目引用层面即杜绝依赖）。

## 2. 领域模型

### 2.1 规则

```csharp
public sealed record AutomationRuleDefinition(
    Guid Id, Guid HomeId, string Name, bool Enabled, int Priority,
    TriggerDefinition Trigger,
    ConditionNode? Conditions,
    IReadOnlyList<ActionDefinition> Actions,
    bool ContinueOnError, int CooldownSeconds, int? MaxRunsPerHour);
```

v1 决策：**每条规则一个主触发**（避免多触发去重语义复杂化）；需要多触发时拆成多条规则或使用场景组合。后续可扩展 `anyOf` 触发器，不影响现有结构。

### 2.2 触发器

| 类型 | JSON | 说明 |
| --- | --- | --- |
| 设备状态 | `{"type":"device_state","deviceId":"...","capability":"Power","to":"on","from":null,"forSeconds":0}` | `to/from` 任一可空；`forSeconds>0` 表示持续满足 |
| 数值阈值 | `{"type":"numeric","deviceId":"...","capability":"Illuminance","op":"lt","value":50}` | `op`: `lt/lte/gt/gte/eq/neq` |
| 时间 | `{"type":"time","at":"23:00","days":["Mon","Tue","Wed","Thu","Fri","Sat","Sun"]}` | 家庭时区，分钟精度 |
| 场景事件 | `{"type":"scene","sceneId":"...","event":"executed"}` | 用于规则串联（需防环，见 §7） |

传感器触发统一走 `numeric` 或 `device_state`（`Presence`/`DoorState`/`Alarm`），不单独建类型。

### 2.3 条件树

```jsonc
{
  "all": [
    { "device_state": { "deviceId": "A", "capability": "Power", "equals": "on" } },
    { "numeric": { "deviceId": "B", "capability": "Illuminance", "op": "lt", "value": 50 } },
    { "time_window": { "start": "22:00", "end": "06:00" } },
    { "any": [ { "home_occupancy": "anyone_home" }, { "device_online": { "deviceId": "C" } } ] }
  ]
}
```

节点类型：`all`、`any`、`not`、`device_state`、`numeric`、`time_window`（支持跨午夜）、`home_occupancy`（`anyone_home/anyone_away/all_away`）、`device_online`、`scene_active`。

求值规则：

- 缺失状态（设备离线/能力不存在）→ 该叶子为 `Unknown`；`Unknown` 按 `false` 处理但会记录原因，便于排查。
- 不做短路优化以外的高级逻辑；`all`/`any` 允许短路，但执行记录保存**所有叶子**求值结果（用于解释「为什么没触发」）。
- `ConditionEvaluator` 是纯函数：输入 `EvaluationContext(HomeSnapshot, TriggerVariables, Now, TimeZone)`，无 I/O、无随机、无时钟直读 → 可用真值表穷举测试。

### 2.4 动作

```jsonc
[
  { "type": "device", "deviceId": "A", "capability": "Brightness", "action": "set", "parameters": { "value": 30 } },
  { "type": "device", "deviceId": "A", "capability": "Power", "action": "on" },
  { "type": "scene", "sceneId": "S1" },
  { "type": "delay", "seconds": 5 },
  { "type": "notify", "message": "客厅有人且光线偏暗，已开灯" }
]
```

- `device` 动作最终转换为 `ExecutionPlan` 的一个步骤；单条规则的多个 device 动作按顺序串行（`Order` 递增），保证因果。
- `scene` 动作调用 `ISceneService`，禁止直接展开场景动作（保持单一执行路径与执行记录）。
- `notify` 在 Phase 5 接入实时推送；Phase 4 只写审计与日志。
- `delay` 不阻塞线程：写入 `ScheduledJobs`，由调度器续跑剩余动作。

## 3. 运行时架构

```
          ┌─────────────── InMemoryEventBus ───────────────┐
DeviceStateChanged / SceneExecuted                         │
          │                                                │
          ▼                                                │
 TriggerMatcher（按规则索引：deviceId→rules, sceneId→rules）│
          │  命中
          ▼
 DebounceTracker（for-duration / pending）
          │  到期或立即
          ▼
 ConditionEvaluator（纯函数，全量记录）
          │  true
          ▼
 CooldownTracker ──► ConflictArbiter ──► ActionExecutor
                        │                    │
                        │ Skip/Queue         ├─ Device → IDeviceControlHub
                        ▼                    ├─ Scene  → ISceneService
                   AutomationRun(Skipped)    ├─ Delay  → IScheduler
                                             └─ Notify → IRealtimeNotifier
                                                    │
                                                    ▼
                                             AutomationRun 落库 + 事件
```

时间源：`TimeTriggerSource` 使用 `PeriodicTimer(1s)` + `IClock`，按家庭时区计算「当前分钟」；同一分钟只触发一次（记录 `lastFiredMinute`）。

### 3.1 编译与热加载

- 启动时从 `Automations` 读取启用规则 → `RuleValidator` 校验 → `RuleCompiler` 生成 `CompiledRule`（预解析条件树、预计算索引、缓存设备引用）。
- 规则变更（CRUD/启用/禁用）通过事件触发重编译；采用「构建新快照 + 原子替换」避免读写竞争。
- 编译失败：保留旧版本继续运行，记录编译错误并在 UI 标红；禁止因单条坏规则导致引擎停止。
- 上限：200 条启用规则；单事件匹配评估目标 < 20ms（索引后通常 < 1ms）。

### 3.2 for-duration 与防抖

`DebounceTracker` 以 `(ruleId, triggerFingerprint)` 为键：

1. 触发首次命中 → 记录 `FirstTrueAt`，若 `forSeconds>0` 则调度到期检查；
2. 期间收到「不再满足」事件 → 取消并清除；
3. 到期时重新求值条件，仍为真则执行；否则记录 `Skipped(condition_lost)`。

时间触发不需要 for-duration（`TimeTrigger` 自带分钟粒度）。

### 3.3 冷却与去重

- `CooldownSeconds`：规则级，执行成功后冷却；冷却期内触发记为 `Skipped(cooldown)`，不写动作审计。
- 事件去重：`triggerFingerprint = hash(triggerType|deviceId|capability|to|from)`；2s 内完全相同事件只处理一次（HA 重连对账、重复推送常见）。
- `MaxRunsPerHour`：滑动窗口计数，超限记为 `Skipped(rate_limited)` 并告警一次。

### 3.4 冲突仲裁

同一设备在短时间窗口内被多个来源操作时：

| 来源 | 默认优先级 |
| --- | --- |
| 用户手动 / 确认后的 AI 操作 | 100 |
| AI 工具直接调用 | 60 |
| 场景 | 70 |
| 自动化规则 | 规则 `Priority`（默认 50） |
| 系统恢复/对账 | 10 |

仲裁逻辑（设备级锁窗口，默认 3s）：

- 新命令优先级 **大于** 当前持有者 → 抢占（记录 `override`）。
- 新命令优先级 **小于** 当前持有者 → `Skip(conflict_lower_priority)`。
- 相等 → 按 `ConflictPolicy`：
  - `Skip`（默认）：跳过并记录；
  - `Override`：新命令覆盖（同一规则内动作串行时使用）；
  - `Queue`：等待锁窗口结束再执行（最多等 10s，超时则 `Skip(queue_timeout)`）。
- 自动化规则可在 `RuntimeSettings` 中覆盖策略，但不允许把 `Queue` 用于非幂等动作（开关/锁）。

### 3.5 执行与失败语义

- 动作按顺序执行；`ContinueOnError=false` 时首个失败即停止，剩余动作记为 `NotRun`。
- 单动作结果：`Succeeded/Unverified/Failed/Rejected/Timeout/Offline/NotRun`。
- `Unverified` 视为「部分失败」，规则状态 `PartiallyFailed`，但在回复/日志中保留「已下发未确认」的语义。
- 规则失败不回滚已执行动作；通知与审计必须包含「哪些成功、哪些失败」。
- 规则执行整体超时 60s（含 delay 不计入，delay 会挂起为独立任务）。

## 4. 调度器

- 接口：
  ```csharp
  Task<Guid> ScheduleAsync(ScheduledAction action, DateTimeOffset runAt, CancellationToken ct);
  Task CancelAsync(Guid jobId, CancellationToken ct);
  ```
- 存储：`ScheduledJobs`（见 DATABASE_DESIGN §3.10）。
- 处理循环：每 1s 查询 `Pending && RunAt <= now`（索引 `IX_ScheduledJobs_Status_RunAt`），原子 `Claim`（`UPDATE ... WHERE Status='Pending'`），执行后置 `Done/Failed`。
- 重启恢复：启动时 `Claimed → Pending`；过期超过 5 分钟的 `Pending` 标记 `Failed(missed)`，不补执行（避免夜间规则在白天突然触发）。
- 重试：`Failed` 仅对读取类动作允许 1 次；写操作不自动重试。
- 时区/夏令时：`RunAt` 统一存 UTC；按家庭时区计算「次日 07:00」等语义；DST 跳变时以绝对时间执行一次并在日志标注。

## 5. 场景设计

### 5.1 执行模型

```
SceneExecutionService.ExecuteAsync(sceneId, CommandContext)
  → 读取场景与动作（按 StepOrder 分组）
  → 组内并行（≤4），组间串行；每步带 DelayMs
  → 生成 ExecutionPlan → IPlanValidator → IDeviceControlHub.ExecutePlanAsync
  → SceneExecutionResult（逐动作状态 + 总耗时）
  → 写 SceneExecuted 事件 + 审计
```

要点：

- 场景动作引用设备能力，不引用 HA 服务；切换适配器无需改场景。
- 场景可被自动化调用、AI 调用、用户手动调用；`ActorType` 必须正确传入以便审计与冲突仲裁。
- 「全屋灯光」类场景按房间/类型动态解析设备（保存时解析为具体 `DeviceId` 列表，执行时跳过禁用/离线设备并记录）。
- 内置 8 个场景允许编辑动作，但不允许删除（`IsBuiltIn=true`）。

### 5.2 内置场景基线

| 场景 | 关键动作 | 冲突/安全 |
| --- | --- | --- |
| 回家 | 玄关/客厅灯 on，客厅空调 26℃ 制冷，窗帘 50%，撤防 | 若门锁未解锁则只开灯 |
| 离家 | 全屋灯 off，空调 off，窗帘全关，进入布防 | 门锁操作需确认；执行前检查无人（雷达 5 分钟） |
| 睡眠 | 全屋灯 off（保留夜灯 10%），窗帘全关，空调 25℃ 静音 | 若有老人在家则保留过道灯 20% |
| 起床 | 主卧灯 60%，窗帘开 80%，主卫灯 on | 与睡眠场景互斥 |
| 观影 | 客厅主灯 off，灯带 15% 暖光，窗帘全关，电视 on，音量 20 | 电视输入源由 HA 决定 |
| 阅读 | 客厅主灯 70% 中性光，灯带 off | |
| 全屋灯光 | 按房间依次开/关；执行前确认无冲突规则 | 夜间降低亮度上限 |
| 空调舒适 | 有人房间空调 26℃，无人房间 off | 门窗开启时跳过该房间 |

具体设备清单随虚拟家庭/真实家庭变化，场景保存的是 `DeviceId` 引用；内置种子在首次启动时绑定当前家庭设备（匹配不到则留空并在 UI 提示）。

## 6. 自动化示例（验收用例）

### 6.1 有人且光线暗则开灯

```jsonc
{
  "name": "客厅有人且暗则开灯",
  "enabled": true,
  "priority": 50,
  "trigger": { "type": "device_state", "deviceId": "<客厅雷达>", "capability": "Presence", "to": "true", "forSeconds": 5 },
  "conditions": {
    "all": [
      { "numeric": { "deviceId": "<客厅光照>", "capability": "Illuminance", "op": "lt", "value": 50 } },
      { "time_window": { "start": "18:00", "end": "23:59" } },
      { "device_state": { "deviceId": "<客厅主灯>", "capability": "Power", "equals": "off" } }
    ]
  },
  "actions": [
    { "type": "device", "deviceId": "<客厅主灯>", "capability": "Power", "action": "on" },
    { "type": "device", "deviceId": "<客厅主灯>", "capability": "Brightness", "action": "set", "parameters": { "value": 60 } }
  ],
  "cooldownSeconds": 300
}
```

预期：雷达持续 5s 有人才触发；亮度足够/非时段/灯已开 → 记录 `Skipped(condition_false)` 及逐条件结果；冷却期内不重复。

### 6.2 离家自动关空调（含 for-duration）

触发：所有雷达 `Presence=false` 持续 600s；条件：门锁 `locked`；动作：三个房间空调 `Power=off`，记录执行结果。中途有人出现 → 取消，不执行。

## 7. 防环与安全

- 场景嵌套：场景动作引用场景必须做深度优先环检测（保存时 + 加载时），最大嵌套 3 层。
- 规则串联：场景触发规则再触发场景时，同样做链式检测；同一 `RunId` 链路深度 > 5 拒绝。
- 夜间限制：23:00–06:00 内，自动化对灯光/电视的自动关闭允许；对门锁/灶具只允许「关闭/上锁」方向，禁止开启。
- 熔断：同一规则 1 小时内失败 ≥ 5 次 → 自动禁用并告警，避免风暴。
- 所有自动化动作都必须走 `IDeviceControlHub`，不得绕过校验与审计。

## 8. 可观测性

- `AutomationRun` 必写：触发快照、逐条件结果、逐动作结果、跳过原因、耗时、`CorrelationId`。
- 结构化日志字段：`AutomationId`、`RuleName`、`TriggerType`、`DeviceId`、`ActionType`、`Status`。
- 指标（Phase 6）：规则触发次数、执行成功率、平均耗时、冲突跳过次数、调度积压数。
- UI「执行记录」支持按规则/时间/状态筛选；「为什么没触发」通过 `SkipReason` + 条件求值结果回答。

## 9. 测试矩阵

| 测试 | 方式 |
| --- | --- |
| 条件真值表 | 对所有节点与嵌套组合穷举，固定快照 |
| 触发器 | 构造事件序列，断言匹配/不匹配 |
| for-duration 边界 | 固定时钟：4.999s / 5.0s / 5.001s |
| 冷却/去重 | 同一指纹重复事件、冷却窗口内外 |
| 冲突仲裁 | 优先级高低/相等、三种策略 |
| 延时与重启 | 调度器写入后重建引擎，任务继续 |
| 场景失败 | 部分设备离线，断言逐动作状态与失败策略 |
| 防环 | 场景互相引用、规则链路过深 |
| 端到端 | 虚拟家庭 + 真实事件，断言设备最终状态与执行记录 |
| 无模型依赖 | 测试进程不注册任何 `IChatModelProvider`，引擎仍全部通过 |
