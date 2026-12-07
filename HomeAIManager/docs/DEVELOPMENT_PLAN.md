# 开发计划（DEVELOPMENT_PLAN）

> 配套文档：`ARCHITECTURE.md`、`DATABASE_DESIGN.md`、`AI_AGENT_DESIGN.md`、`DEVICE_DESIGN.md`、`AUTOMATION_DESIGN.md`、`TEST_PLAN.md`。
> 阶段划分遵循 `AGENTS.md` 第十一节。每个任务必须可独立构建、可测试、可验收后再进入下一个。

## 0. 执行原则

1. 一次只交付一个任务；任务完成后必须 `dotnet build` + `dotnet test`（前端任务加 `npm run build`）。
2. 每个任务结束时更新受影响文档，不允许「代码先行、文档欠账」持续累积。
3. 禁止用空接口/空实现「占位交付」；不可用时返回明确的 `NotSupported` 错误并记录原因。
4. 外部依赖（DeepSeek、HA）在测试中一律使用桩，CI 不消耗真实额度、不依赖网络。
5. 表中「前置」未完成时不得提前开工；跨阶段依赖按表中顺序执行。
6. **执行顺序说明（重要）**：AGENTS.md 的 Phase 2（AI）在 Phase 3（设备）之前，但 AI 工具必须依赖设备抽象。为不破坏阶段目标，实际执行顺序为：
   - Phase 1 → F2-01 ~ F2-05（工具使用 `FakeDeviceHub` 完成单测）→ **F3-01 / F3-02 / F3-03 / F3-04**（提供真实设备抽象与虚拟家庭）→ **F2-06**（端到端对话）→ F3-05 ~ F3-07 → Phase 4。
   - 也允许 F3-01 与 F2-01 并行启动（设备模型不依赖 AI），但 F2-03 的最终接线必须在 F3-02 之后验收。

## 1. 任务总览

| ID | 任务 | 阶段 | 前置 | 主要产出 |
| --- | --- | --- | --- | --- |
| F1-01 | 解决方案骨架与工程规范 | Phase 1 | - | sln、10 个类库、CPM、gitignore、构建脚本 |
| F1-02 | Shared 内核 | Phase 1 | F1-01 | Result/Error、异常体系、IClock/IIdGenerator、事件契约 |
| F1-03 | Domain 模型与数据库 | Phase 1 | F1-02 | 实体、DbContext、迁移、种子数据 |
| F1-04 | 横切能力：配置/日志/异常/关联 ID | Phase 1 | F1-03 | Serilog、ProblemDetails、CorrelationId、健康检查 |
| F1-05 | 前端框架与 12 个页面骨架 | Phase 1 | F1-01 | Vue3+TS+Vite+Element Plus、路由、布局、API 客户端 |
| F1-06 | 测试基础设施 | Phase 1 | F1-03 | xUnit、WebApplicationFactory、内存仓储、固定时钟 |
| F1-07 | 首阶段验收与文档同步 | Phase 1 | F1-04~06 | 构建/测试通过、README 运行说明、验收记录 |
| F2-01 | 模型 Provider 抽象与 DeepSeek 接入 | Phase 2 | F1-06 | `IChatModelProvider`、OpenAI 兼容客户端、DeepSeek 实现、假 Provider |
| F2-02 | 流式响应与工具调用分片聚合 | Phase 2 | F2-01 | SSE 解析、`ToolCallCollector`、增量事件 |
| F2-03 | 工具框架与家庭工具（9 必需 + ControlDevices） | Phase 2 | F2-02 + F3-01 | `IAgentTool`、注册表、schema 校验、工具实现 |
| F2-04 | Agent 编排循环 | Phase 2 | F2-03 | `AgentOrchestrator`、轮次/调用上限、计划守卫 |
| F2-05 | 会话持久化与上下文管理 | Phase 2 | F2-04 | `ConversationService`、`ContextBuilder`、摘要 |
| F2-06 | 对话 API 与前端对话界面 | Phase 2 | F2-05 + F3-04 | 流式端点、历史记录、AI 模型管理页、工具调用时间线 |
| F3-01 | 统一设备与能力模型 | Phase 3 | F1-06（可与 F2 并行） | 能力目录、参数校验、安全策略 |
| F3-02 | 设备控制中枢 | Phase 3 | F3-01 | 超时/幂等/审计/执行后验证、执行计划 |
| F3-03 | 虚拟设备适配器与虚拟家庭 | Phase 3 | F3-02 | 10 灯/15 开关/3 空调等完整虚拟世界、故障注入 |
| F3-04 | 家庭/房间/设备 API 与管理界面 | Phase 3 | F3-03 | CRUD、设备列表/详情、虚拟控制台 |
| F3-05 | HA REST 适配器与实体映射 | Phase 3 | F3-02 | `HaRestClient`、`HaEntityMapper`、全量同步 |
| F3-06 | HA WebSocket 监听与断线恢复 | Phase 3 | F3-05 | 认证、`subscribe_entities`、重连、对账 |
| F3-07 | 真实 HA 联调（依赖环境） | Phase 3 | F3-06 + HAOS | 联调报告、映射修正、故障演练 |
| F4-01 | 场景管理与执行引擎 | Phase 4 | F3-04 | 场景 CRUD、计划执行、内置 8 场景 |
| F4-02 | 自动化规则模型与 CRUD | Phase 4 | F4-01 | 触发/条件/动作 JSON 模型、校验、编译 |
| F4-03 | 事件总线与触发器 | Phase 4 | F4-02 | 状态/传感器/时间/场景触发 |
| F4-04 | 条件求值与持续时间 | Phase 4 | F4-03 | AND/OR 条件树、for-duration、防抖 |
| F4-05 | 调度、延时、冷却与冲突仲裁 | Phase 4 | F4-04 | ScheduledJobs、冷却去重、优先级仲裁 |
| F4-06 | 场景/自动化管理界面 | Phase 4 | F4-05 | 规则编辑、条件树编辑器、执行记录 |
| F5-01 | 家庭状态聚合与环境视图 | Phase 5 | F4-06 | 快照、房间聚合、缓存、环境接口 |
| F5-02 | 成员、偏好与记忆 | Phase 5 | F5-01 | 成员模型、偏好注入、长期记忆 |
| F5-03 | 多步骤规划与计划确认 | Phase 5 | F5-02 | `PlanGuard`、确认流、危险操作拦截 |
| F5-04 | 执行结果验证与主动建议 | Phase 5 | F5-03 | 验证报告、主动提醒、建议生成 |
| F5-05 | AI 决策过程可视化 | Phase 5 | F5-04 | 决策时间线、工具调用详情、结果对比 |
| F6-01 | 典型家庭场景端到端测试 | Phase 6 | F5-05 | 回家/观影/睡眠/安防场景测试 |
| F6-02 | 异常与恢复测试 | Phase 6 | F6-01 | 离线/超时/重启/数据库故障演练 |
| F6-03 | 性能与长稳 | Phase 6 | F6-02 | 压测数据、内存/句柄泄漏检查 |
| F6-04 | 发布打包与运维文档 | Phase 6 | F6-03 | 发布包、部署说明、备份恢复 |

## 2. Phase 1：基础项目（下一步执行）

### F1-01 解决方案骨架与工程规范

- **目标**：建立可构建的 10 个项目骨架与统一工程规范，不写业务逻辑。
- **模块/文件**：`HomeAIManager.sln`、`src/*/*.csproj`、`Directory.Build.props`、`Directory.Packages.props`、`.editorconfig`、`.gitignore`、`scripts/build.ps1`、`scripts/test.ps1`。
- **技术要点**：
  - 全部 `net10.0`；`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors` 仅在 CI 打开；`InvariantGlobalization=false`（中文排序/日期）。
  - 中央包管理：EF Core 10、Serilog.AspNetCore、xunit.v3、Microsoft.AspNetCore.Mvc.Testing。
  - Api 使用 Minimal API + 分组扩展方法，不引入 MediatR/AutoMapper 等非必要框架。
  - `git init`（当前目录尚非 Git 仓库），提交前确认 `.gitignore` 生效。
- **依赖**：无。**测试**：`dotnet build` 通过；三个测试项目可运行空测试。
- **验收**：`dotnet build HomeAIManager.sln` 成功；项目引用方向符合 `ARCHITECTURE.md` §5；无警告升级为错误。

### F1-02 Shared 内核

- **目标**：提供全系统统一的返回结果、错误码、异常、时间与 ID 抽象。
- **模块/文件**：`src/HomeAI.Shared/Results/{Result,ResultT,Error,ErrorCodes}.cs`、`Exceptions/*.cs`、`Time/{IClock,SystemClock}.cs`、`Ids/IIdGenerator.cs`、`Events/{IEventBus,HomeEvent,IRealtimeNotifier}.cs`。
- **技术要点**：
  - `Result` 用于业务层返回，不吞异常；基础设施故障抛 `AppException` 派生异常。
  - `ErrorCodes` 使用字符串常量（如 `device.offline`、`ai.provider_timeout`、`tool.invalid_arguments`），前端按码提示。
  - `IClock.UtcNow` 贯穿全局，禁止业务代码直接用 `DateTime.UtcNow`（用分析器/代码评审保证）。
  - `IEventBus` 仅定义契约，实现放 Infrastructure；事件为不可变 record。
- **依赖**：F1-01。**测试**：`Result` 组合与错误码单测；固定时钟测试。
- **验收**：Shared 不引用 EF/ASP.NET Core；全仓库 grep 不到业务层直接使用 `DateTime.UtcNow`（种子/迁移除外）。

### F1-03 Domain 模型与数据库

- **目标**：落地 `DATABASE_DESIGN.md` 中的实体、关系、索引与首个迁移。
- **模块/文件**：`src/HomeAI.Domain/Entities/*.cs`、`Enums/*.cs`；`src/HomeAI.Infrastructure/Persistence/{HomeAIDbContext,Configurations/*,Migrations/*}`、`Seeding/DefaultHomeSeeder.cs`。
- **技术要点**：
  - Guid 主键，SQLite 以 TEXT 存储；时间统一 UTC；JSON 字段用 `ValueConverter` + `JsonSerializerOptions`（camelCase，枚举字符串）。
  - 并发控制：`Devices`、`Automations`、`Scenes` 增加 `Version`（`int`，`IsConcurrencyToken`）。
  - 启动时 `Migrate()`；开启 WAL/`busy_timeout`/`foreign_keys`。
  - 种子：1 个家庭 + 11 个房间；不种设备（设备由适配器发现/虚拟播种）。
- **依赖**：F1-02。**测试**：迁移可在空库执行两次（幂等）；种子不重复；关系删除行为测试。
- **验收**：`dotnet ef database update` 成功；`data/homeai.db` 生成；表/索引与设计文档一致。

### F1-04 横切能力：配置、日志、异常、关联 ID

- **目标**：任何请求都可追踪、可诊断，错误格式统一。
- **模块/文件**：`src/HomeAI.Api/Program.cs`、`Middleware/{CorrelationIdMiddleware,ExceptionHandlingMiddleware}.cs`、`Endpoints/SystemEndpoints.cs`；`src/HomeAI.Infrastructure/Logging/SerilogSetup.cs`。
- **技术要点**：
  - Serilog：Console + 按天滚动文件，输出模板含 `CorrelationId`；敏感字段脱敏。
  - `AppException` → `ProblemDetails`（含 `code`、`traceId`、`correlationId`）；未知异常统一 500 且不泄漏堆栈。
  - `/health/live`（进程存活）、`/health/ready`（数据库可写）。
  - 全局请求日志含方法、路径、状态码、耗时；不记录请求体。
- **依赖**：F1-03。**测试**：异常映射矩阵测试；关联 ID 透传测试；健康检查集成测试。
- **验收**：任意 4xx/5xx 返回 ProblemDetails；日志文件可检索到同一 correlationId。

### F1-05 前端框架与 12 个页面骨架

- **目标**：可运行的 Web 管理后台外壳，覆盖 AGENTS 要求的全部页面入口。
- **模块/文件**：`web/`（Vite 配置、`src/main.ts`、`router`、`layouts/AdminLayout.vue`、`views/*`、`api/http.ts`、`stores/*`、`types/api.d.ts`）。
- **技术要点**：
  - Vue 3 `<script setup>` + TS strict；Pinia 管理状态；Element Plus 按需引入（`unplugin-vue-components`）。
  - 路由懒加载；菜单与 AGENTS 第九节一一对应：仪表盘、家庭、房间、设备、场景、自动化、AI 模型、对话记录、工具调用、设备日志、虚拟设备、系统设置。
  - `http.ts` 统一处理 ProblemDetails、`X-Correlation-Id` 展示；开发代理 `/api`、`/ws` → `http://localhost:5080`。
  - 页面先做真实骨架（表格/表单容器/空状态），不放编造数据。
- **依赖**：F1-01。**测试**：`npm run build` 通过；路由可达性冒烟（Vitest + happy-dom）。
- **验收**：`npm run dev` 后可访问全部 12 个页面；刷新不 404；构建产物无 TS 错误。

### F1-06 测试基础设施

- **目标**：让后续每个任务都能「先写测试再写实现」。
- **模块/文件**：`tests/HomeAI.TestSupport/{FakeClock,InMemoryRepositories,ScriptedChatModelProvider,StubHttpMessageHandler,VirtualWorldBuilder}.cs`、`tests/HomeAI.IntegrationTests/TestWebAppFactory.cs`。
- **技术要点**：
  - 集成测试用临时目录 SQLite（每测试类独立文件），禁用 HA 适配器，启用虚拟适配器。
  - `ScriptedChatModelProvider` 支持按脚本返回文本、工具调用分片、错误、慢流。
  - 不引入 Testcontainers（无 Docker）。
- **依赖**：F1-03。**测试**：基础设施自测（fake 行为、临时库清理）。
- **验收**：`dotnet test` 可跑通示例集成测试（访问 `/health/live`）。

### F1-07 首阶段验收与文档同步

- **目标**：Phase 1 可交付基线。
- **内容**：README（环境、启动、端口、配置）、验收清单、已知问题、下一步（F2-01）说明；核对文档与实现差异并修正。
- **验收**：干净克隆 → `dotnet build` / `dotnet test` / `npm ci && npm run build` 全部通过；无未提交密钥；`docs/` 更新记录。

## 3. Phase 2：AI Agent

### F2-01 模型 Provider 抽象与 DeepSeek 接入

- **目标**：业务层只依赖统一接口，DeepSeek 仅是一个 Provider 实现。
- **模块/文件**：`src/HomeAI.Ai/Abstractions/{IChatModelProvider,IChatModelProviderFactory,ModelCapabilities}.cs`、`Models/{ChatRequest,ChatMessageDto,TokenUsage,ChatStreamEvent}.cs`、`Providers/OpenAiCompatible/{OpenAiCompatibleChatProvider,OpenAiWireModels,StreamParser}.cs`、`Providers/DeepSeek/DeepSeekChatProvider.cs`、`ProviderRegistry.cs`；`Infrastructure/Persistence/AiModelConfigRepository.cs`。
- **技术要点**：
  - `POST {BaseUrl}/chat/completions`，`Authorization: Bearer`；`stream=true` + `stream_options.include_usage=true`。
  - 能力标志：`SupportsToolCalling`、`SupportsThinking`、`SupportsStrictTools`、`MaxContextTokens`。默认对话 `thinking: {"type":"disabled"}`（避免 `tool_choice` 限制与 `temperature` 失效）。
  - 历史消息**不回传** `reasoning_content`；只存库用于审计。
  - 错误映射：400/401/402/422/429/500/503、`insufficient_system_resource` → 明确错误码；429/5xx 仅在未收到首 token 时退避重试（最多 2 次）。
  - 密钥来源：环境变量优先，其次 DataProtection 密文；日志与 API 响应均掩码。
- **依赖**：F1-06。**测试**：Wire 模型序列化快照测试；`HttpMessageHandler` 桩测试错误映射与重试；无 API Key 时启动不失败。
- **验收**：配置切换 `ProviderKey` 即可替换实现；业务层无 `DeepSeek` 硬编码字符串（仅注册表键名）。

### F2-02 流式响应与工具调用分片聚合

- **目标**：正确解析 SSE，支持文本增量与工具调用增量。
- **模块/文件**：`Providers/OpenAiCompatible/StreamParser.cs`、`Agent/ToolCallCollector.cs`、`Models/ChatStreamEvent.cs`。
- **技术要点**：
  - SSE 按 `data:` 行解析，`[DONE]` 结束；忽略空行/注释；单行上限 1MB 防御。
  - 工具调用分片按 `index` 聚合：首片含 `id`/`name`，后续仅 `arguments` 片段；结束后整体 JSON 解析。
  - 参数非法 JSON → 生成 `tool.invalid_arguments` 工具结果回填模型（不抛异常中断流）。
  - 增量事件顺序保证：`delta` 与 `tool_call` 不交错重排；`completed` 携带 `finishReason` 与 usage。
- **依赖**：F2-01。**测试**：真实 DeepSeek 流片段（脱敏 fixture）逐段回放；超长/截断/乱序分片测试。
- **验收**：分片重组结果与期望 JSON 完全一致；异常流不泄漏到客户端。

### F2-03 工具框架与家庭工具（9 个必需 + ControlDevices）

- **目标**：AI 只能通过受控工具访问家庭系统。
- **模块/文件**：`src/HomeAI.Ai/Abstractions/{IAgentTool,IToolRegistry}.cs`、`Tools/{ToolContext,ToolSchemaBuilder,ToolArgumentReader,ToolRegistry}.cs`、`Tools/BuiltIn/*.cs`（GetHomeStatus、GetDeviceList、GetDeviceStatus、ControlDevice、ControlDevices、ExecuteScene、GetSceneList、GetAutomationList、GetEnvironment、GetUserPreferences）。
- **技术要点**：
  - `IAgentTool.Definition` 返回 name/description/JSON Schema；`ExecuteAsync(ToolContext, JsonElement, ct)`。
  - 参数校验：必填、类型、枚举、范围、未知字段拒绝；错误信息面向模型可读（便于自我纠正），但不得泄露内部细节。
  - 工具只调用 `IDeviceQueryService` / `IDeviceControlHub` / `ISceneService` / `IAutomationQueryService` / `IHomeStatusProvider` / `IUserPreferenceService`。
  - 统一结果结构：`{ ok, data?, error?{code,message}, meta?{count,truncated} }`；列表默认截断 50 条并标注。
  - `ControlDevice` 单设备；`ControlDevices`（批量）必须走 `ExecutionPlan` 校验。
- **依赖**：F2-02 + F3-01（设备抽象）。**测试**：以 `FakeDeviceHub` / `FakeDeviceQueryService` 完成每个工具的参数校验、未知工具拒绝、超时、权限拒绝、结果截断；接线真实 Hub 后再补 1 条集成用例。
- **验收**：工具 schema 可被 DeepSeek 接受；非法参数不会触达设备层。

### F2-04 Agent 编排循环

- **目标**：完成「理解 → 调工具 → 看结果 → 继续/收尾」的闭环。
- **模块/文件**：`Agent/{AgentOrchestrator,AgentRunOptions,AgentEvent,PlanGuard}.cs`。
- **技术要点**：
  - 最大 6 轮、每轮最多 8 个工具调用；同一工具同名重复调用且参数相同 → 短路返回缓存结果并提示模型。
  - 工具执行顺序：读取类可并行，写入类串行（保证因果清晰）；单次命令超时默认 10s。
  - 流式输出 `AgentEvent`：`delta`、`tool_call`、`tool_result`、`confirmation_required`、`done`、`error`。
  - 达到轮次上限时，追加一次「禁止调用工具，直接总结」的收尾调用；仍失败则返回明确的 `ai.iteration_limit`。
- **依赖**：F2-03。**测试**：脚本化 Provider 验证 0/1/N 次工具调用、重复调用短路、上限收尾、取消令牌。
- **验收**：所有分支有测试；取消请求 500ms 内停止外部调用。

### F2-05 会话持久化与上下文管理

- **目标**：多轮对话可用、可追溯、上下文可控。
- **模块/文件**：`Conversations/{ConversationService,IConversationStore,ContextBuilder,TokenEstimator,ConversationSummarizer}.cs`；`Infrastructure/Persistence/{ConversationRepository,ChatMessageRepository}.cs`。
- **技术要点**：
  - 保留最近 12 条消息 + 更早内容滚动摘要（阈值 24 条触发）；总提示预算默认 12k tokens，超限先裁摘要再裁历史。
  - 系统提示三段：角色与边界、工具使用规范与安全策略、当前家庭快照（只读）。
  - 工具结果注入前压缩（>2KB 截断并附 `truncated=true`）。
  - 会话标题：首条用户消息截断生成，不额外调用模型。
- **依赖**：F2-04。**测试**：上下文裁剪、摘要触发、token 估算、消息顺序与角色交替约束。
- **验收**：20 轮对话后仍满足上下文预算；重启后历史可继续对话。

### F2-06 对话 API 与前端对话界面

- **目标**：用户可通过 Web 完成真实对话与设备控制。
- **模块/文件**：`Api/Endpoints/ChatEndpoints.cs`、`Realtime/ChatStreamWriter.cs`；`web/src/views/ChatView.vue`、`components/{ChatBubble,ToolCallTimeline,ModelSelector}.vue`、`composables/useChatStream.ts`、`stores/chat.ts`；`views/AiModelsView.vue`。
- **技术要点**：
  - `POST /api/chat/messages/stream`（SSE）、`GET /api/chat/conversations`、`GET /api/chat/conversations/{id}/messages`、`DELETE`。
  - 模型配置 CRUD：名称、Provider、BaseUrl、Model、温度、最大 tokens、思考模式；密钥只写不读。
  - 前端流式渲染，工具调用分阶段展示（调用中/成功/失败），失败可重试。
  - 错误提示映射错误码；请求取消（Stop 按钮）调用 `AbortController`。
- **依赖**：F2-05 + F3-04（需要真实设备与虚拟世界才能端到端验收）。**测试**：SSE 集成测试（脚本 Provider）；前端 store 单测；构建通过。
- **验收**：`关闭客厅灯` 能真实改变虚拟设备状态，并在工具时间线显示调用与结果；不能只返回「已完成」文本。

## 4. Phase 3：家庭控制中枢

### F3-01 统一设备与能力模型

- **目标**：设备能力与参数域成为唯一事实来源。
- **模块/文件**：`Devices/Models/{DeviceDescriptor,DeviceStateSnapshot,DeviceCommand,CapabilityValue}.cs`、`Devices/Capabilities/{CapabilityCatalog,CapabilityDefinition,CapabilityValidator}.cs`、`Devices/Safety/{ISafetyPolicy,SafetyPolicy}.cs`。
- **技术要点**：
  - 能力：`Power`、`Brightness(1-100)`、`ColorTemperature(2200-6500K)`、`Color(hsv)`、`TargetTemperature(16-32)`、`HvacMode`、`FanMode`、`Position(0-100)`、`Volume(0-100)`、`Playback`、`LockState`、`Presence`、`Temperature/Humidity/Illuminance`、`DoorState`、`Alarm`、`Battery`。
  - 能力目录声明：值类型、范围、单位、可写性、验证方式、HA 服务映射模板（映射由适配器使用）。
  - 设备类型到能力集合的兼容矩阵（Light 必须含 Power；Climate 必须含 TargetTemperature 等）。
- **依赖**：F1-06（可与 Phase 2 并行，不依赖 AI）。**测试**：每个能力的边界值表驱动测试；非法能力/设备类型组合拒绝。
- **验收**：越界参数（亮度 101、温度 40）在进入适配器前被拒绝。

### F3-02 设备控制中枢

- **目标**：所有设备写入的唯一、可靠入口。
- **模块/文件**：`Devices/Control/{DeviceControlHub,IdempotencyCache,CommandAuditor,ExecutionPlanExecutor,CommandVerifier}.cs`、`Devices/Abstractions/{IDeviceAdapter,IDeviceControlHub,IDeviceStateStore,IPlanValidator}.cs`。
- **技术要点**：
  - `IDeviceAdapter`：`DiscoverAsync`、`GetStateAsync`、`ExecuteAsync`、`IAsyncEnumerable<AdapterEvent> WatchAsync`。
  - 超时（默认 10s）+ 断开联动；重试仅限幂等动作（查询、纯设置），开关类不自动重试。
  - 幂等键：`IdempotencyKey` 或 `sha256(deviceId+capability+normalizedParams)`，TTL 5s。
  - 命令后验证：等待状态达到目标（亮度 ±2、温度 ±0.5、位置 ±5），3s 超时 → `Unverified`。
  - 执行计划：步骤含 `Order/Phase`、`ContinueOnError`、`Condition`；整份计划先校验后执行，输出逐步骤结果。
- **依赖**：F3-01。**测试**：超时、离线、部分失败、幂等、验证失败、计划非法、并发同设备命令。
- **验收**：所有失败都能给出明确状态而不是「假成功」；审计表有完整记录。

### F3-03 虚拟设备适配器与虚拟家庭

- **目标**：无硬件即可完整开发与演示。
- **模块/文件**：`Devices.Virtual/{VirtualDeviceAdapter,VirtualDeviceRuntime,VirtualWorldSeeder,VirtualFaultInjector,VirtualEntity}.cs`；种子数据见 `DATABASE_DESIGN.md` §7。
- **技术要点**：
  - 与 HA 相同的 `IDeviceAdapter` 契约；内部状态机按能力响应（如亮度渐变可简化为立即生效 + 可配置延迟）。
  - 故障注入：离线、超时、拒绝、延迟、状态漂移；通过 API 开关（仅虚拟控制台可调用）。
  - 传感器仿真：毫米波存在、门窗、温湿度；支持手动事件与简单周期变化。
  - 事件通过 `Channel` 推送，避免轮询。
- **依赖**：F3-02。**测试**：设备控制全能力测试、故障注入矩阵、事件推送顺序。
- **验收**：种子后 10 灯/15 开关/3 空调/3 窗帘/3 雷达/1 电视/1 门锁/油烟机/燃气灶/2 浴霸/传感器均可见可控。

### F3-04 家庭/房间/设备 API 与管理界面

- **目标**：用户可管理家庭结构与设备，观察状态变化。
- **模块/文件**：`Api/Endpoints/{HomeEndpoints,RoomEndpoints,DeviceEndpoints,VirtualEndpoints}.cs`、`Realtime/EventWebSocketEndpoint.cs`；`web/src/views/{HomeView,RoomsView,DevicesView,VirtualConsoleView}.vue`、`components/{DeviceCard,CapabilityEditor,StateBadge}.vue`、`composables/useEventStream.ts`。
- **技术要点**：
  - 设备列表支持房间/类型/在线状态过滤与分页；详情展示能力与最近命令。
  - 手动控制走同一 `IDeviceControlHub`；按钮按能力动态渲染。
  - WebSocket 订阅状态变化，前端乐观更新 + 服务端状态校正。
  - 虚拟控制台：注入故障、触发传感器事件、重置世界（仅开发环境启用）。
- **依赖**：F3-03。**测试**：API 契约测试；WS 广播测试；前端 store 单测。
- **验收**：网页上控制灯/空调/窗帘后 1s 内状态更新；刷新后状态不丢失。

### F3-05 HA REST 适配器与实体映射

- **目标**：用真实 HA API 替换虚拟适配器而不改业务层。
- **模块/文件**：`Devices.HomeAssistant/{HomeAssistantAdapter,HaRestClient,HaEntityMapper,HaEntityRegistry,HaOptions}.cs`。
- **技术要点**：
  - REST：`GET /api/`（连通性）、`GET /api/states`、`POST /api/services/{domain}/{service}`、`Authorization: Bearer`。
  - 实体发现：优先 `config/entity_registry/list_for_display`（WS）或 `/api/states` 过滤域；区域映射到房间。
  - 域名映射：`light/switch/climate/cover/media_player/lock/sensor/binary_sensor/fan`；服务调用参数严格按能力目录映射（如 `brightness_pct`、`color_temp_kelvin`）。
  - 超时、429、5xx、鉴权失败单独错误码；Token 只从环境变量读取。
- **依赖**：F3-02。**测试**：HTTP 桩验证请求体与错误映射；录制 fixture 的实体→能力映射表驱动测试。
- **验收**：同一场景在 `Adapters:HomeAssistant:Enabled=true` 下无需修改场景/自动化代码即可运行。

### F3-06 HA WebSocket 监听与断线恢复

- **目标**：秒级状态同步与可靠重连。
- **模块/文件**：`Devices.HomeAssistant/{HaWebSocketClient,HaReconnectPolicy,HaMessageRouter}.cs`。
- **技术要点**：
  - `/api/websocket`：`auth_required` → `auth` → `auth_ok`；`id` 自增关联 `result`；订阅 `subscribe_entities`（增量 a/c/r）。
  - 心跳 `ping/pong`（30s）；断线指数退避（1s→30s，带抖动）；重连成功后全量拉取状态对账，差异发事件。
  - 单连接串行发送命令；事件处理与命令响应分离，避免阻塞。
  - 连接状态暴露为 `AdapterHealth`，前端仪表盘可见。
- **依赖**：F3-05。**测试**：进程内假 HA WS 服务（认证成功/失败、断线重连、乱序响应、重复事件）。
- **验收**：拔网 30s 后恢复，状态最终一致；重复事件不产生重复自动化触发。

### F3-07 真实 HA 联调（依赖 HAOS 环境）

- **前置**：VMware 中 HAOS 已部署、创建长期令牌、放置虚拟实体（可用 HA 模板灯/输入布尔模拟）。
- **内容**：连通性验证、实体映射修正、服务调用实测、延迟与错误率记录、故障演练（停 HA/改令牌）。
- **验收**：输出联调报告；`docs/DEVICE_DESIGN.md` 的映射表与实际一致；虚拟/真实切换只需改配置。

## 5. Phase 4：场景与自动化

### F4-01 场景管理与执行引擎
- **模块**：`Automation/Scenes/{ISceneService,SceneService,SceneExecutionService,SceneSeeder}.cs`、`SceneEndpoints.cs`、`ScenesView.vue`。
- **要点**：场景有序动作、组内并行、失败策略、执行结果记录；内置 8 个场景（回家/离家/睡眠/起床/观影/阅读/全屋灯光/空调舒适），全部可编辑。
- **测试/验收**：场景执行计划生成、失败中断/继续、空场景、设备离线；执行后状态与预期一致并落库。

### F4-02 自动化规则模型与 CRUD
- **模块**：`Automation/Rules/{AutomationRuleDefinition,TriggerDefinition,ConditionNode,ActionDefinition,RuleCompiler,RuleValidator,RuleRepository}.cs`、`AutomationEndpoints.cs`。
- **要点**：规则用 JSON 存储并由领域模型校验；名称唯一；启用/禁用；优先级 0–100；编辑后热重载编译。
- **测试/验收**：非法规则拒绝并给出字段级错误；循环引用（场景调用场景）拒绝；CRUD 后引擎立即生效。

### F4-03 事件总线与触发器
- **模块**：`Automation/Rules/Triggers/{TriggerMatcher,DeviceStateTrigger,TimeTrigger,SceneTrigger}.cs`、`Infrastructure/Events/InMemoryEventBus.cs`。
- **要点**：状态触发支持 `to/from/for`；时间触发支持每日时刻 + 星期掩码；传感器阈值；同事件多次到达去重。
- **测试/验收**：触发匹配表驱动测试；无匹配不执行；事件丢失时定时兜底不重复执行。

### F4-04 条件求值与持续时间
- **模块**：`Automation/Rules/Conditions/{ConditionEvaluator,ConditionNodes/*,EvaluationContext}.cs`、`DebounceTracker.cs`。
- **要点**：纯函数求值，AND/OR/NOT 嵌套；条件包含设备状态、数值比较、时间窗口、家庭占用、在线状态；`for` 到期复核，触发源不再成立则取消。
- **测试/验收**：真值表覆盖所有节点与嵌套；for-duration 用固定时钟测试边界（等于/小于/大于）。

### F4-05 调度、延时、冷却与冲突仲裁
- **模块**：`Automation/Rules/{AutomationScheduler,DelayActionExecutor,CooldownTracker,ConflictArbiter,AutomationEngine}.cs`、`ScheduledJobs` 存储。
- **要点**：`DelayAction` 持久化，重启恢复；冷却与去重按「规则+触发指纹」；同设备冲突按优先级 + 仲裁策略（Skip/Override/Queue），手动命令优先。
- **测试/验收**：重启后延时动作继续执行；高优先级规则抢占可观测；冷却期内不重复执行。

### F4-06 场景/自动化管理界面
- **模块**：`web/src/views/{ScenesView,AutomationsView,AutomationRunsView}.vue`、`components/{ConditionTreeEditor,ActionEditor,TriggerEditor}.vue`。
- **要点**：可视化条件树编辑、动作排序、执行记录与失败原因查看；保存前本地校验 + 服务端校验。
- **测试/验收**：可创建「有人且光线暗则开灯」规则并真实触发；执行记录包含触发快照与逐动作结果。

## 6. Phase 5：AI 家庭决策

### F5-01 家庭状态聚合与环境视图
- **模块**：`HomeState/{HomeStatusAggregator,HomeSnapshot,RoomSnapshot,IEnvironmentService,EnvironmentService}.cs`。
- **要点**：2s 缓存；房间级聚合（灯数量、占用、温度）；全局指标（在家/离家、夜间、门锁、燃气）；数据只来自 `IDeviceStateStore`。
- **测试/验收**：聚合计算单测；状态缺失标记 `Unknown` 而非默认值；AI 快照与界面一致。

### F5-02 成员、偏好与记忆
- **模块**：`HomeState/{MemberService,UserPreferenceService,MemoryService}.cs`、`MemoryFacts` 表。
- **要点**：偏好（温度、亮度、作息）显式配置优先，学习型偏好本阶段只记录不自动生效；记忆事实带置信度与来源。
- **测试/验收**：偏好注入系统提示；「按我的习惯」能读取偏好并解释依据；无偏好时不编造。

### F5-03 多步骤规划与计划确认
- **模块**：`Ai/Agent/{PlanGuard,ConfirmationService}.cs`、`Api/Endpoints/ConfirmationEndpoints.cs`、前端确认弹窗。
- **要点**：写操作 >1 设备必须为 `ExecutionPlan`；危险能力（锁/灶具）返回 `confirmation_required`；确认令牌 60s 过期、一次性；计划校验失败原因可读。
- **测试/验收**：未确认不执行；重复确认幂等；拒绝后不产生设备命令。

### F5-04 执行结果验证与主动建议
- **模块**：`Ai/Decision/{ExecutionVerifier,SuggestionService}.cs`。
- **要点**：对比「期望状态 vs 实际状态」，差异写入对话与工具记录；主动建议基于确定性规则（如夜间开门、CO 超标），不依赖模型在线。
- **测试/验收**：验证失败的回复明确标注部分失败；建议有明确依据与关闭方式。

### F5-05 AI 决策过程可视化
- **模块**：`views/ConversationsView.vue`、`components/DecisionTimeline.vue`、`Api/Endpoints/AuditEndpoints.cs`。
- **要点**：展示意图识别、工具调用参数/结果、计划校验、执行与验证时间线；支持按会话/设备/时间检索。
- **测试/验收**：时间线与数据库记录一致；不含密钥与隐私字段。

## 7. Phase 6：测试与交付

### F6-01 典型家庭场景端到端测试
- **内容**：回家、离家、观影、就寝、起床、安防（门锁+雷达）、厨房（油烟/燃气）。
- **验收**：每条场景脚本化执行，断言设备最终状态、执行记录、AI 回复中的真实结果。

### F6-02 异常与恢复测试
- **内容**：设备离线、命令超时、HA 断线、模型 429/超时、SQLite 锁、进程重启。
- **验收**：无假成功、无未处理异常、重启后状态与定时任务恢复。

### F6-03 性能与长稳
- **内容**：1000 设备状态事件/分钟、50 并发对话流、24h 长跑。
- **验收**：事件处理 P95 < 100ms；内存稳定无持续增长；日志无刷屏。

### F6-04 发布打包与运维文档
- **内容**：publish 脚本、wwwroot 托管、服务安装、数据库备份/恢复、升级迁移、配置清单。
- **验收**：在干净 Windows 机器按文档 30 分钟内可运行。

## 8. 里程碑与完成定义（DoD）

| 里程碑 | 包含任务 | 可演示能力 |
| --- | --- | --- |
| M1 基础平台 | F1-01 ~ F1-07 | **已完成**：前后端可跑、管理后台 12 页、日志/异常/数据库/测试基础设施就绪 |
| M2 对话可用 | F2-01 ~ F2-06 | DeepSeek 真对话、流式输出、工具调用可视化 |
| M3 家庭可控 | F3-01 ~ F3-07 | 虚拟家庭完整可控，HA 可切换 |
| M4 自动化闭环 | F4-01 ~ F4-06 | 场景与规则真实触发，可观测可追溯 |
| M5 家庭 Agent | F5-01 ~ F5-05 | 上下文决策、计划确认、结果验证 |
| M6 可交付 | F6-01 ~ F6-04 | 端到端场景、恢复能力、发布包 |

> 说明：M2 的 F2-06 按 §0.6 的执行顺序在 F3-04 之后完成；M2 与 M3 存在一段交错，里程碑按「可演示能力」划分，不严格按编号先后。

单个任务 DoD：

1. 代码符合分层与命名规范，无新增警告。
2. 新增/修改逻辑有对应测试，关键分支覆盖率 ≥ 80%。
3. 文档同步（设计/接口/配置/迁移）。
4. 演示脚本可复现（命令 + 预期输出）。
5. 无密钥、无调试残留、无 `TODO` 代替实现。

## 9. 实施记录与下一步

### 已完成（2026-11-17）

| 任务 | 状态 | 实际产出 |
| --- | --- | --- |
| F1-01 | 完成 | `HomeAIManager.sln`（13 个项目）、中央包管理、`NuGet.config`、`global.json`（SDK 10.0.402 + MTP 测试）、`.editorconfig`、`.gitignore`、`scripts/build.ps1`、`scripts/test.ps1` |
| F1-02 | 完成 | `Result/Result<T>/Error/ErrorCodes`、`AppException` 体系、`IClock/SystemClock`、`IIdGenerator/GuidIdGenerator`（UUIDv7）、`IEventBus/IRealtimeNotifier`；19 个单元测试 |
| F1-03 | 完成 | 19 张表的实体与 EF 配置、`InitialCreate` 迁移、SQLite WAL/Pragma 初始化、1 家庭 + 11 房间 + 8 内置场景幂等种子、SaveChanges 自动 ID/时间/版本；3 个集成测试；`/health/live`、`/health/ready` 实际可访问 |
| HA 接口预埋（F3-05 部分提前） | 完成 | `IDeviceAdapter`/`IDeviceAdapterRegistry`、`HomeAssistantOptions` + 校验、REST 客户端、实体/能力映射、命令映射、健康检查、只读发现、轮询状态流；`/api/adapters/{key}/health` 与 `/devices`；新增 24 个单元测试，总计 43 个单元 + 3 个集成测试 |
| F1-04 | 完成 | Serilog（Console + 按天滚动文件）、`CorrelationIdMiddleware`（X-Correlation-Id 透传/校验）、`ExceptionHandlingMiddleware`、404/405 ProblemDetails、请求日志（不含头/体/查询串）；集成测试新增 7 条（总计 10 条集成测试） |
| F1-05 | 完成 | Vue 3 + TS + Vite 8 + Element Plus 管理后台：12 个页面路由、侧边栏布局、Pinia、统一 `ApiError`/ProblemDetails 解析、请求关联 ID；首页接真实 `/health/live`、`/health/ready`、`/api/adapters`；前端 7 个单元测试，`typecheck` 与生产构建通过 |
| F1-06 | 完成（可预置部分） | `TempDirectory`、`TestWebAppFactory` 配置覆盖 + 临时目录清理、AI Provider 契约（`IChatModelProvider`/`ChatRequest`/`ChatStreamEvent`）与 `ScriptedChatModelProvider`；单元测试 49 条。内存仓储随 F2-05/F3-02 的端口落地时补充（不创建空实现） |
| F1-07 | 完成 | `scripts/build.ps1`、`scripts/test.ps1` 纳入前端 `typecheck/test/build`；Phase 1 全量构建、后端测试、前端测试与生产构建通过；README/设计文档同步 |
| F2-01 | 完成 | `IChatModelProvider` 契约、`OpenAiCompatibleChatProvider`（DeepSeek / OpenAI 兼容）、SSE 流解析、工具调用分片聚合、429/5xx 首 token 前重试、错误码映射、`ChatModelProviderRegistry` + `ChatModelProviderFactory`、环境变量密钥解析、DB 模型配置读取 |
| F2-02 | 完成 | SSE `data:` 帧解析、`[DONE]`、文本/思考增量、按 index 聚合工具参数分片、usage 与 finish_reason 映射；请求体包含 `stream_options.include_usage`、`thinking` 显式开关，且不回传 `reasoning_content` |
| F3-01 | 完成 | 统一能力目录（19 种能力、设备类型兼容矩阵、范围/枚举/单位）、`CapabilityValidator`（类型/范围/只读/未知参数/颜色校验）、`SafetyPolicy`（燃气灶、门锁、夜间/离家、确认流）与 DI 注册；新增 28 个测试，总计 90 个单元测试 |
| F3-02 | 完成 | `DeviceStateStore`、`DeviceControlHub`（校验→安全→在线→幂等→适配器→超时→执行后验证→审计）、`CommandVerifier`、`CommandIdempotencyCache`、`PlanValidator`、`ExecutionPlan` 顺序执行与 `NotRun`、SQLite 审计存储；新增 10 个测试，总计 100 个单元测试 |
| F2-03 | 完成（工具框架） | `IAgentTool`/`IToolRegistry`、JSON Schema 构造、参数读取与校验、10 个工具（9 必需 + `ControlDevices`）、超时与错误映射；新增 10 个测试，总计 110 个单元测试。DI 激活推迟到 F2-06（依赖的场景/自动化/家庭状态端口尚未实现，避免空实现） |
| F2-04 | 完成 | `AgentOrchestrator` 多轮循环：流式文本/思考透传、工具分片聚合、工具结果回填、重复调用短路、单轮/总调用与轮次上限、失败事件、取消；新增 6 个测试，总计 116 个单元测试 |
| F2-05 | 完成 | `ConversationStore`（SQLite 会话/消息/摘要）、`ConversationService`、`ContextBuilder`（系统提示、摘要、最近消息、token 预算裁剪）、`TokenEstimator`、`ModelConversationSummarizer`；新增 7 个单元 + 2 个集成测试，总计 123 单元 / 14 集成 |
| F2-06 | 完成 | 对话 SSE API、会话列表/详情/历史/删除、AI 模型 CRUD、AI 对话页、模型管理页、对话记录页 |
| F3-03 | 完成 | `VirtualDeviceRuntime`、`VirtualDeviceAdapter`、`VirtualWorldSeeder`（53 个设备：10 灯/15 开关/3 空调/3 窗帘/3 雷达/电视/门锁/油烟机/燃气灶/2 浴霸/13 传感器）、故障注入、状态事件 |
| F3-04 | 完成（虚拟设备链路） | 设备入库、房间名映射、设备列表/详情/手动控制 API、WebSocket `/ws/events` 状态推送、设备管理页、后台状态同步 |
| F3-05 | 完成（显式覆盖） | HA REST 发现结果统一入库；支持 `EntityOverrides`（房间/hidden/类型字段）；HA 区域自动映射需实体注册表，当前以覆盖配置实现 |
| F3-06 | 完成（代码） | `HaWebSocketClient`：认证、`state_changed` 订阅、指数退避重连、消息解析；`WatchAsync` 默认走 WebSocket，可配置回退轮询；协议解析测试 |
| F3-07 | 部分完成 | HA 200 连通（约 11ms）、`Healthy`、1227 状态映射 275 设备、鉴权/超时故障演练通过；现场可控实体全部 `unavailable`，服务调用成功路径待补测。详见 `docs/HA_INTEGRATION_REPORT.md` |
| F4-01 | 完成 | 8 个内置场景动作、场景列表/详情/执行、CRUD API、场景卡片与动作编辑器（参数 JSON、顺序、延时、失败继续） |
| F4-02 | 完成 | 规则模型、JSON 序列化、校验、CRUD API、热重载、自动化编辑表单（触发/条件/动作） |
| F4-03 | 完成 | 设备状态/数值/时间/场景触发器、`state_changed` 接入、事件指纹去重、场景执行事件串联 |
| F4-04 | 完成 | AND/OR/NOT、设备状态、数值、时间窗口、家庭占用条件下求值；for-duration 延迟复核；条件结果落执行记录 |
| F4-05 | 完成 | 冷却、`MaxRunsPerHour`、`ScheduledJobs` 持久化与重启恢复、延时续跑、Skip/Override/Queue 仲裁、TriggerSnapshot |
| F4-06 | 完成 | 场景/自动化编辑 UI、执行记录与触发快照/条件/动作结果展开 |
| F5-01 | 完成 | `HomeSnapshotCalculator` 纯函数聚合、2s TTL 缓存、房间/全局指标、门锁/燃气/占用 Unknown 语义、环境视图、`/api/home/status`、`/api/home/environment`、Dashboard 展示 |
| F5-02 | 完成 | `MemberService`、偏好显式/推断与成员覆盖、`MemoryService`（置信度/标签/来源）、偏好与记忆注入系统提示、成员/偏好/记忆 API 与家庭管理页 |
| F5-03 | 完成 | `PlanGuard` 多设备写入守卫、`ConfirmationService`（60s 一次性令牌、重复确认幂等）、确认 API、`confirmation_required` SSE、对话确认弹窗；确认后以用户身份重新校验执行，拒绝不产生命令 |
| F5-04 | 完成 | `ExecutionVerifier` 期望/实际比对、验证结果写入对话与 `ToolInvocations`、`verification` SSE、工具调用记录页；`SuggestionEngine`/`SuggestionService` 确定性建议与 Dashboard 卡片 |
| F5-05 | 完成 | 决策时间线 API、`DecisionTimeline` 组件、模型/上下文/消息原文/思考/工具参数/结果/验证差异展示；会话记录页支持「决策时间线 / 消息原文」切换 |
| F6-01 | 完成 | 回家/离家/观影/就寝/起床场景、自动化联动、安防门锁、厨房油烟/燃气灶、AI 工具真实结果端到端测试；修复 Power 动作 `set` 种子缺陷、设备目录并发同步、自动化规则即时加载与测试数据库隔离 |
| F6-02 | 完成 | 离线设备结构化失败、命令超时、HA 未配置/鉴权/超时、模型 429/超时、模型连接重置重试、流式异常降级为 SSE error（不再未处理 500）、SQLite BUSY→503+Retry-After、ScheduledJobs 重启恢复；前端全局错误边界 |
| F6-03 | 部分完成 | 1000 设备事件 P95<100ms、50 并发对话流、RealtimeHub 慢客户端 500 条有界缓冲、`scripts/soak.ps1` 与 24h 操作文档；24h 实跑待执行 |

### 实施中的调整（已同步文档）

1. xUnit v3 在 .NET 10 下必须使用 MTP 模式：`global.json` 增加 `"test": { "runner": "Microsoft.Testing.Platform" }`；`dotnet test --solution` 存在多项目握手缺陷，改为按项目执行。
2. 解决方案文件使用经典 `.sln`（`dotnet new sln --format sln`），避免旧工具不识别 `.slnx`。
3. SQLite 下 `decimal` 支持有限，`AiModelConfig.Temperature`、偏好/记忆 `Confidence` 改为 `double`。
4. `Device`/`Scene`/`Automation` 唯一索引带 `WHERE IsDeleted = 0` 过滤，保证软删除后仍可重新创建同名/同外部标识实体。
5. HA 适配器按「接口预埋」提前落地：只读发现与服务映射已可用，但**不写数据库、不接入控制中枢**；`WatchAsync` 暂用轮询，F3-06 升级 WebSocket，避免在无 HA 环境下编写未经验证的协议实现。

### 下一步

1. **F6-04**：发布打包与运维文档。
2. **F6-03 长跑补测**：按 `docs/PERFORMANCE_AND_SOAK.md` 执行 24h。
3. **F3-07 补测**：可控实体上线后完成服务调用与状态验证实测。

### Phase 1 验收结论

- 构建：0 警告 / 0 错误（CI 模式）。
- 测试：49 个单元测试、10 个集成测试、7 个前端测试全部通过。
- 运行：`/health/live`、`/health/ready`、`/api/adapters/homeassistant/health` 可访问；SQLite 自动迁移与种子正常。
- 前端：12 个页面可达，首页展示真实健康/适配器状态，Vite 代理联调通过。
- HA：`http://homeassistant.local` 连通正常，令牌鉴权成功，发现 275 个映射设备；受现场可控实体全部离线限制，F3-07 标记为部分完成，详见 `docs/HA_INTEGRATION_REPORT.md`。
