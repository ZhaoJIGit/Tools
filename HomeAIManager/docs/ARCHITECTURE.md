# 系统架构设计（ARCHITECTURE）

> 本文档是 HomeAIManager Phase 1 的架构基线，与根目录 `AGENTS.md` 保持一致。
> 若本文与 `AGENTS.md` 冲突，以 `AGENTS.md` 为准。

## 1. 架构定位

- 形态：**模块化单体（Modular Monolith）**，单进程、单数据库、单部署单元，不拆分微服务。
- 结构：按业务能力拆分为多个类库（Assembly），用**项目引用方向**强制约束依赖，避免模块互相穿透。
- 边界：AI 层只负责理解、规划、调用工具；设备控制、场景、自动化全部由确定性业务模块执行。
- 可替换点：大模型 Provider、设备适配器（虚拟 / Home Assistant）、交互入口（Web / 未来语音）。
- 运行前提：不依赖真实硬件即可完整运行，虚拟设备适配器为一等公民。

## 2. 环境基线（已实测）

| 项 | 实测结果 | 结论 |
| --- | --- | --- |
| .NET SDK | 10.0.402（同时存在 8.0.408 / 9.0.319） | 采用 `net10.0`（AGENTS 优先 .NET 10 LTS） |
| ASP.NET Core Runtime | 10.0.13 | 满足 |
| Node.js | v24.13.0 | 满足（Vite 7 / Vue 3） |
| npm | 11.6.2 | 满足 |
| Git | 2.49.0.windows.1 | 满足；当前目录**尚未初始化为仓库** |
| Docker | 未安装 | 不影响；HA 计划运行于 VMware 虚拟机 |
| Home Assistant | `homeassistant.local:8123` / `localhost:8123` / 网关均不可达 | **当前无可用 HA**；Phase 3 先做虚拟设备，HA 适配器用假服务验证，真实联调待 HAOS 虚拟机就绪 |
| 现有代码 | Phase 1-3 代码完成 + F4 核心：13 个项目、Vue 3 后台、Provider/SSE、控制中枢、工具/Agent、会话、虚拟家庭、HA REST/WS、场景执行、自动化引擎/API；133 单元 + 19 集成 + 7 前端测试 | F4 UI/调度持久化与 HA 联调待补 |

缺失依赖的安装方式（按需，不在本次执行）：

- .NET 10 SDK：`winget install Microsoft.DotNet.SDK.10`
- Node.js 22+：`winget install OpenJS.NodeJS.LTS`
- Home Assistant OS：VMware Workstation + 官方 HAOS 虚拟磁盘（`.vmdk`），首次启动后接入家庭网络
- Docker（可选，替代方案）：`winget install Docker.DockerDesktop`

## 3. 总体分层

```
┌──────────────────────────────────────────────────────────────┐
│ 交互层 (Web)                                                  │
│  Vue 3 管理后台 / 对话界面 / 虚拟设备控制台                    │
└───────────────▲──────────────────────────▲───────────────────┘
                │ HTTP JSON + SSE          │ WebSocket 事件
┌───────────────┴──────────────────────────┴───────────────────┐
│ HomeAI.Api       端点、鉴权、校验、异常、实时推送、DI 组合      │
└───┬──────────────┬──────────────┬──────────────┬─────────────┘
    │              │              │              │
┌───▼──────┐ ┌─────▼──────┐ ┌─────▼──────┐ ┌─────▼────────────┐
│HomeAI.Ai │ │HomeAI.     │ │HomeAI.     │ │HomeAI.HomeState   │
│Agent/工具│ │Automation  │ │Devices     │ │家庭状态/偏好/环境  │
│Provider  │ │场景+规则   │ │能力/控制中枢│ │                   │
└───┬──────┘ └─────┬──────┘ └─────┬──────┘ └─────┬────────────┘
    │              │              │              │
    └──────────────┴──────┬───────┴──────────────┘
                          │ 只依赖抽象
┌─────────────────────────▼────────────────────────────────────┐
│ HomeAI.Domain   实体、枚举、领域规则（无 EF / 无 HTTP）          │
│ HomeAI.Shared   Result、异常、时钟、ID、事件契约、DTO 基础类型    │
└─────────────────────────▲────────────────────────────────────┘
                          │ 实现端口
┌─────────────────────────┴────────────────────────────────────┐
│ HomeAI.Infrastructure   EF Core / SQLite / 仓储实现 / 审计写入   │
│ HomeAI.Devices.Virtual  虚拟设备适配器                          │
│ HomeAI.Devices.HomeAssistant  HA REST + WebSocket 适配器        │
└───────────────────────────────────────────────────────────────┘
```

关键规则：

1. `Domain` / `Shared` 不引用任何其他项目，也不引用 EF Core、HttpClient、ASP.NET Core。
2. 业务模块（Ai / Automation / Devices / HomeState）只依赖 `Domain`、`Shared` 与**其他模块暴露的接口**。
3. 适配器（Virtual / HomeAssistant）实现 `IDeviceAdapter`，由 `Api` 决定注册哪些。
4. 只有 `Api` 与 `Infrastructure` 知道 EF Core 和具体外部 API。
5. 业务模块永远不直接 `new HttpClient`，也不直接访问 `DbContext`。

## 4. 解决方案目录

```
HomeAIManager/
├─ AGENTS.md
├─ HomeAIManager.sln
├─ Directory.Build.props            # net10.0 / nullable / warnings-as-errors(仅 CI)
├─ Directory.Packages.props         # 中央包版本管理
├─ .editorconfig
├─ .gitignore
├─ docs/
│  ├─ ARCHITECTURE.md
│  ├─ DEVELOPMENT_PLAN.md
│  ├─ DATABASE_DESIGN.md
│  ├─ AI_AGENT_DESIGN.md
│  ├─ DEVICE_DESIGN.md
│  ├─ AUTOMATION_DESIGN.md
│  ├─ HOME_ASSISTANT_SETUP.md
│  └─ TEST_PLAN.md
├─ src/
│  ├─ HomeAI.Shared/
│  ├─ HomeAI.Domain/
│  ├─ HomeAI.Infrastructure/
│  ├─ HomeAI.Devices/
│  ├─ HomeAI.Devices.Virtual/
│  ├─ HomeAI.Devices.HomeAssistant/
│  ├─ HomeAI.HomeState/
│  ├─ HomeAI.Automation/
│  ├─ HomeAI.Ai/
│  └─ HomeAI.Api/
├─ tests/
│  ├─ HomeAI.TestSupport/
│  ├─ HomeAI.UnitTests/
│  └─ HomeAI.IntegrationTests/
├─ web/                              # Vue 3 + TS + Vite
└─ scripts/
   ├─ build.ps1
   └─ test.ps1
```

各项目内部一律使用「按功能分目录」而非「按技术分目录」（例如 `Devices/Capabilities/`、`Devices/Control/`、`Devices/Abstractions/`），单个文件聚焦单一职责。

### 前端结构（`web/`）

```
web/src/
├─ api/           http.ts（fetch + ProblemDetails → ApiError + 关联 ID）、system.ts
├─ components/    PagePlaceholder 等通用组件
├─ layouts/       AdminLayout（侧边栏 + 顶栏）
├─ navigation/    menu.ts（12 个管理菜单）
├─ router/        12 个管理路由 + 未知路径重定向
├─ stores/        system.ts（健康状态与适配器状态）
├─ styles/        全局样式
├─ types/         API 类型
└─ views/         Dashboard + 11 个页面骨架
```

- 开发环境：`npm run dev`（5173），Vite 代理 `/api`、`/health`、`/ws` 到 `http://localhost:5080`。
- 组件：Element Plus 全量注册；当前以简单可靠优先，页面稳定后再评估按需引入以减小包体。
- 错误处理：后端 `application/problem+json` 统一转换为 `ApiError`，页面可直接展示 `code`、`correlationId` 与字段错误。
- 数据真实性：仅首页调用真实健康/适配器接口；其余页面在对应 Phase 接入前只展示空状态与计划能力，不编造数据。

## 5. 项目职责与依赖矩阵

| 项目 | 职责 | 允许引用 |
| --- | --- | --- |
| `HomeAI.Shared` | `Result` / `Error`、`AppException` 体系、`IClock`、`IIdGenerator`、事件契约 `IEventBus`、`IRealtimeNotifier`、通用 DTO | 无（仅 BCL） |
| `HomeAI.Domain` | 实体、枚举、能力定义常量、领域不变量（如场景顺序、能力取值域） | Shared |
| `HomeAI.Devices` | 统一设备/能力模型、`IDeviceAdapter`、`IDeviceControlHub`、`IDeviceStateStore`、命令幂等与校验、执行计划模型 | Domain, Shared |
| `HomeAI.Devices.Virtual` | 虚拟设备运行时、故障注入、状态仿真、事件推送 | Devices, Domain, Shared |
| `HomeAI.Devices.HomeAssistant` | HA REST/WS 客户端、实体映射、重连、状态同步 | Devices, Domain, Shared |
| `HomeAI.HomeState` | 家庭快照聚合、房间/成员/环境、用户偏好、AI 上下文只读视图 | Devices, Domain, Shared |
| `HomeAI.Automation` | 场景定义与执行、自动化规则、触发/条件/动作、调度、冲突仲裁 | Devices, HomeState, Domain, Shared |
| `HomeAI.Ai` | `IChatModelProvider`、DeepSeek/OpenAI 兼容实现、Agent 循环、工具注册与校验、上下文构建、对话持久化端口 | Devices, HomeState, Automation, Domain, Shared |
| `HomeAI.Infrastructure` | `HomeAIDbContext`、EF 配置与迁移、仓储实现、审计/日志落库、内存事件总线实现、DataProtection | 全部业务模块（实现其端口）+ Domain + Shared |
| `HomeAI.Api` | 端点、请求校验、ProblemDetails、鉴权、CORS、WebSocket 广播、SSE 流、DI 组合、托管服务启动 | 全部 |
| `HomeAI.TestSupport` | 假模型 Provider、内存仓储、虚拟世界构建器、固定时钟、HTTP/WS 桩 | 业务模块 + Domain + Shared |
| `HomeAI.UnitTests` | 纯逻辑测试 | TestSupport + 被测算模块 |
| `HomeAI.IntegrationTests` | `WebApplicationFactory` 端到端 | Api + TestSupport |

依赖方向是单向的，禁止出现「Devices 引用 Ai」「Automation 引用 Ai」「Domain 引用 EF」这类反向依赖。

## 6. 核心运行时流程

### 6.1 对话 + 工具调用（最重要的一条链路）

```
POST /api/chat/messages/stream
  → ChatEndpoints           校验 ConversationId / 内容长度
  → ConversationService     取/建会话，落库用户消息
  → ContextBuilder          系统提示 + 家庭快照 + 最近 N 条消息 + 摘要
  → AgentOrchestrator       最多 6 轮循环
       ├─ IChatModelProvider.StreamAsync(request)
       │    → ChatStreamEvent: delta / reasoning / tool_call_delta / completed
       ├─ ToolCallCollector  按 index 聚合参数分片，校验 JSON 与 schema
       ├─ ToolRegistry.InvokeAsync(toolName, args, ToolContext)
       │    → 工具只调用 IDeviceControlHub / ISceneService / IHomeStatusProvider
       ├─ 结果作为 role=tool 消息回填，继续下一轮
       └─ 无 tool_calls 或达到轮次上限 → 结束
  → 持久化 assistant 消息、工具调用记录、token 用量
  → SSE 输出 delta / tool_call / tool_result / done
```

安全约束：AI 只产出「工具调用」与「执行计划」，所有落设备操作都必须经过 `IDeviceControlHub` 的校验、超时、幂等、审计与结果验证。危险能力（门锁、燃气灶）默认拒绝，需用户确认后由带用户身份的命令重新提交。

### 6.2 设备命令

```
调用方（Ai 工具 / 场景 / 自动化 / REST）
  → IDeviceControlHub.ExecuteAsync(DeviceCommand, CommandContext)
      1. 找设备、校验归属与启用状态
      2. ICapabilityValidator 校验动作与参数范围
      3. ISafetyPolicy 检查（锁、灶具、离家模式等）
      4. 幂等键（CommandId / 参数指纹）去重
      5. IDeviceAdapter.ExecuteAsync  带超时 + 有限重试（仅幂等动作）
      6. 等待状态事件达到期望值（ICommandVerifier，默认 3s）
      7. 写 DeviceCommandAudit，返回 CommandResult{Status: Succeeded|Unverified|Failed}
```

### 6.3 场景执行

```
ISceneService.ExecuteAsync(sceneId, context)
  → 读取 Scene + 有序 SceneActions
  → 转换为 ExecutionPlan（按 Order 分组，组内并行、组间串行）
  → IPlanValidator 校验整份计划（设备存在、能力支持、参数合法、步数上限）
  → IDeviceControlHub.ExecutePlanAsync(plan)
  → 汇总 SceneExecutionResult（逐动作状态），失败策略：ContinueOnError / StopOnError
```

### 6.4 自动化

```
设备状态事件 / 定时 Tick / 场景事件
  → InMemoryEventBus
  → AutomationEngine.Handle(event)
      → CompiledRule.TriggerMatcher 匹配
      → DebounceTracker 处理 for-duration 与冷却
      → ConditionEvaluator 评估 AND/OR 条件树（纯函数，可单测）
      → ConflictArbiter 判定是否被高优先级规则占用
      → ActionExecutor 顺序执行；DelayAction 写入 ScheduledJobs
      → 写 AutomationRun 执行记录
```

自动化引擎不引用 `HomeAI.Ai`，模型离线时仍可完整运行。

### 6.5 HA 状态同步

```
Api 托管服务 → HomeAssistantAdapter.StartAsync
  → HaRestClient 拉取 /api/states 做首次全量同步
  → HaWebSocketClient 连接 /api/websocket
      auth_required → auth(access_token) → auth_ok
      subscribe_entities(entity_ids) → event(a/c/r 增量)
  → HaEntityMapper 映射到统一能力状态
  → IDeviceStateStore.Apply(externalId, snapshot)
  → 发布 DeviceStateChanged 事件 → 自动化 / 实时推送 / 状态落库
  → 断线：指数退避 + 抖动重连；重连成功后全量对账
```

## 7. 关键接口清单

| 接口 | 所在项目 | 说明 |
| --- | --- | --- |
| `IDeviceAdapter` | Devices | 适配器最小契约：发现、读状态、执行、状态流 |
| `IDeviceControlHub` | Devices | 唯一设备操作入口 |
| `IDeviceStateStore` | Devices | 运行时状态权威源（内存） |
| `IDeviceQueryService` | Devices | 面向 UI/工具的只读查询（含房间/类型过滤） |
| `IPlanValidator` | Devices | 执行计划合法性校验 |
| `ICapabilityValidator` | Devices | 能力与参数校验 |
| `ISafetyPolicy` | Devices | 危险操作拦截与确认要求 |
| `ISceneService` | Automation | 场景 CRUD 与执行 |
| `IAutomationEngine` | Automation | 启停规则、重载规则、手动触发 |
| `IConditionEvaluator` | Automation | 条件树求值（纯函数） |
| `IScheduler` | Automation | 延时/定时任务（可持久化恢复） |
| `IHomeStatusProvider` | HomeState | 家庭快照 |
| `IUserPreferenceService` | HomeState | 用户偏好 |
| `IChatModelProvider` | Ai | 单次模型调用（流式） |
| `IChatModelProviderFactory` | Ai | 依据模型配置创建 Provider |
| `IAgentOrchestrator` | Ai | 多轮工具调用编排 |
| `IAgentTool` / `IToolRegistry` | Ai | 工具定义、注册、调用 |
| `IContextBuilder` | Ai | 提示词与上下文组装 |
| `IConversationStore` | Ai | 会话与消息持久化端口 |
| `IEventBus` | Shared | 模块间事件（进程内） |
| `IRealtimeNotifier` | Shared | 推送设备/自动化/对话事件到 WebSocket 客户端 |
| `IClock` / `IIdGenerator` | Shared | 可测试的时间与 ID |

接口一律放在「使用方或所属模块」中，由 `Api` 的 DI 组装；实现类保持 `internal` 或明确命名空间，避免跨层误用。

## 8. 实时通信协议

### 8.1 WebSocket（设备与系统事件）

- 端点：`/ws/events`，客户端连接后发送：
  ```json
  { "type": "subscribe", "topics": ["device.state", "automation.run", "scene.executed"] }
  ```
- 服务端推送统一信封：
  ```json
  { "type": "device.state", "ts": "2026-11-17T08:00:00Z", "payload": { } }
  ```
- 只读推送，不接受业务命令（命令走 HTTP，便于鉴权与审计）。
- 心跳：服务端每 30s 发送 `{"type":"ping"}`，客户端回 `{"type":"pong"}`；2 次未响应断开。

### 8.2 对话流（HTTP + SSE）

- `POST /api/chat/messages/stream`，`Content-Type: text/event-stream`。
- 事件名：`delta`（文本增量）、`reasoning`（可选思考摘要）、`tool_call`、`tool_result`、`confirmation_required`、`done`（含 usage 与最终消息 ID）、`error`（含 code/message）。
- 选择 SSE 而非 WebSocket 的原因：对话是「请求-流式响应」模型，SSE 天然支持断点语义与代理友好；WebSocket 只承担多路广播。

## 9. 配置与密钥

配置来源优先级：`appsettings.json` → `appsettings.{Environment}.json` → 环境变量 → 用户机密（仅开发）。

```jsonc
{
  "Database": { "Provider": "Sqlite", "ConnectionString": "Data Source=data/homeai.db" },
  "Adapters": {
    "Virtual": { "Enabled": true, "SeedSampleHome": true, "LatencyMs": 80 },
    "HomeAssistant": { "Enabled": false, "BaseUrl": "http://homeassistant.local:8123", "TokenEnvVar": "HA_TOKEN" }
  },
  "Ai": {
    "DefaultModelConfig": "DeepSeek-Flash",
    "RequestTimeoutSeconds": 60,
    "MaxToolIterations": 6,
    "MaxToolCallsPerTurn": 8
  },
  "Automation": { "TickSeconds": 1, "MaxRules": 200 },
  "Logging": { "MinimumLevel": "Information" }
}
```

- API Key 不写入 `appsettings.json`。支持两种来源：环境变量（推荐）与数据库密文（DataProtection 加密）。查询接口只返回掩码（`sk-****abcd`）。
- `.gitignore` 必须包含：`appsettings.*.local.json`、`*.db`、`*.db-shm`、`*.db-wal`、`web/node_modules/`、`data/`、`.env`。
- 日志禁止输出 Authorization、API Key、HA Token、完整用户对话内容（对话正文只落库，不落日志）。

## 10. 错误处理与日志

- 异常体系：`AppException(code, message, httpStatus)`，派生 `ValidationException`、`NotFoundException`、`ConflictException`、`DeviceOfflineException`、`CommandTimeoutException`、`ProviderException`、`ToolExecutionException`、`SafetyViolationException`。
- 所有端点返回 RFC 7807 `ProblemDetails`，字段：`type`、`title`、`status`、`code`、`detail`、`traceId`、`correlationId`；字段级错误放入 `errors`，附加上下文放入 `details`。
- `CorrelationIdMiddleware` 为每个请求生成/透传 `X-Correlation-Id`（限 1–64 位 `[A-Za-z0-9._-]`，非法值自动替换），写入响应头、`TraceIdentifier` 与 Serilog `LogContext`，并落到审计记录。
- 未匹配路由（404）与不支持的方法（405）同样返回 ProblemDetails；未知异常统一 500 / `internal.error`，不返回堆栈与内部消息。
- 日志：Serilog（Console + 按天滚动文件 `logs/homeai-YYYYMMDD.log`，保留 14 天），结构化字段 `CorrelationId`、`Method`、`Path`、`StatusCode`、`Elapsed`，业务日志可追加 `ConversationId`、`ToolCallId`、`DeviceId`、`AutomationId`、`ProviderKey`、`DurationMs`。
- 请求日志不记录请求头、请求体与查询字符串；外部调用（DeepSeek、HA）只记录耗时与结果码，不记录密钥和完整响应体。

## 11. 安全与权限（当前阶段）

- 单一家庭成员模型，暂不做多租户；所有资源按 `HomeId` 归属校验。
- 关键操作（门锁、燃气灶、离家全屋断电类）默认 `RequiresConfirmation = true`。
- AI 角色不能修改模型配置、不能禁用自动化、不能删除设备。
- 设备命令参数必须经过能力目录的范围校验（如亮度 1–100、目标温度 16–32、窗帘 0–100）。
- 未来接入语音/多用户时，认证入口在 `Api` 层扩展，业务模块保持不变。

## 12. 部署与运行

- 开发：`dotnet run --project src/HomeAI.Api`（http://localhost:5080）+ `npm run dev`（http://localhost:5173，Vite 代理 `/api`、`/ws` 到 5080）。
- 生产（Windows 本机）：`dotnet publish -c Release` 后作为 Windows 服务或计划任务运行；`web` 构建产物复制到 `wwwroot`，由 API 静态托管 + SPA fallback。
- 数据库：SQLite 单文件，启动时自动 `Migrate()`；启用 `journal_mode=WAL`、`busy_timeout=5000`、`foreign_keys=ON`。
- 进程重启恢复：设备状态从 `DeviceStates` 快照恢复（标记 `Stale` 直到适配器首次同步）；定时任务从 `ScheduledJobs` 恢复；自动化规则启动时编译加载。

## 13. 与 AGENTS.md 的对应关系

| AGENTS.md 要求 | 架构落点 |
| --- | --- |
| AI 与设备控制分离 | `HomeAI.Ai` 只依赖 `IDeviceControlHub` 等接口，不接触适配器 |
| 所有操作经统一控制接口 | `DeviceControlHub` 是唯一写入口，含校验/幂等/审计/验证 |
| 自动化不依赖大模型 | `HomeAI.Automation` 不引用 `HomeAI.Ai` |
| 模型可替换 | `IChatModelProviderFactory` + 配置驱动，业务层无 DeepSeek 字样 |
| 设备平台可替换 | `IDeviceAdapter` 双实现（虚拟 / HA） |
| 虚拟设备与真实设备同接口 | 两个适配器共用统一能力模型与状态存储 |
| 工具参数校验、审计 | `IToolRegistry` + `ToolArgumentReader` + `ToolInvocations` 表 |
| 多设备任务生成可验证计划 | `ExecutionPlan` + `IPlanValidator` + `IDeviceControlHub.ExecutePlanAsync` |
| 日志与异常统一 | `AppException` + ProblemDetails + Serilog 结构化日志 |

## 14. 已知风险与设计决策

1. **DeepSeek 思考模式与工具调用存在约束**：`tool_choice=required`/指定工具在思考模式下会返回 400；思考模式会忽略 `temperature`；`reasoning_content` 不应回填到下一轮上下文。因此对话默认 `thinking=disabled`（低延迟、工具稳定），另设 `deep` 预设按需开启，并由 `ModelCapabilities` 声明各项能力。
2. **DeepSeek `strict` 工具模式是 Beta 且要求所有属性 `required`、`additionalProperties=false`**，与「可选参数」天然冲突。默认不启用 strict，改由服务端 `ToolArgumentReader` + schema 校验保证安全；strict 作为可选能力保留。
3. **当前无可用 HA 实例**：HA 适配器在 Phase 3 先以「录制的报文 fixture + 进程内假 HA 服务」验证，真实 HAOS 虚拟机就绪后再联调。这是外部依赖，不是架构阻塞项。
4. **SQLite 并发**：采用 WAL + 单写者模式；高频设备状态以内存为准、批量/去抖落库，避免每帧写盘。
5. **不用 SignalR**：实时推送事件量小、协议简单，直接用原生 WebSocket 减少客户端依赖；对话流用 SSE。若未来协议复杂度上升再评估。
6. **不做通用插件系统**：工具与 Provider 都通过显式注册，拒绝反射扫描带来的隐式行为与启动开销。

## 15. 架构验收标准（Phase 1）

- `dotnet build` 与 `dotnet test` 在干净环境通过（无 HA、无 API Key）。
- 解决方案中不存在循环项目引用；`Domain`/`Shared` 不引用 EF Core/ASP.NET Core。
- 前端可启动并访问 12 个管理页面骨架，能调用健康检查接口。
- 配置、日志、异常、审计四条横切能力可用，且有对应测试。
