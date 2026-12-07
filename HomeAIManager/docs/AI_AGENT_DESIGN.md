# AI Agent 设计（AI_AGENT_DESIGN）

> 目标：让 AI 能理解意图、调用受控工具、组合多设备任务，同时保证「模型可替换、操作可审计、结果可验证」。
> 相关文档：`ARCHITECTURE.md` §6.1、`DEVICE_DESIGN.md`、`AUTOMATION_DESIGN.md`。

## 1. 职责边界

| 属于 AI 层 | 不属于 AI 层 |
| --- | --- |
| 意图理解、自然语言回复 | 设备协议与 HA 通信 |
| 选择并调用工具 | 设备参数与安全校验（由控制中枢执行） |
| 生成多步骤执行计划 | 计划合法性判定（由 `IPlanValidator` 执行） |
| 组织上下文与摘要 | 自动化规则执行 |
| 解释执行结果 | 设备状态权威存储 |

硬性规则：AI 层**不得**直接引用 `HomeAI.Devices.Virtual` / `HomeAI.Devices.HomeAssistant`，不得直接访问 `DbContext`，不得拼接 SQL 或执行任意代码。

## 2. 模块结构

```
HomeAI.Ai/
├─ Abstractions/
│  ├─ IChatModelProvider.cs
│  ├─ IChatModelProviderFactory.cs
│  ├─ ModelCapabilities.cs
│  ├─ IAgentOrchestrator.cs
│  ├─ IChatModelConfigStore.cs        # 配置读取端口（实现在 Infrastructure）
│  ├─ ISecretResolver.cs
│  ├─ IConversationStore.cs
│  ├─ IContextBuilder.cs
│  └─ IAgentTool.cs / IToolRegistry.cs
├─ Models/
│  ├─ ChatRequest.cs / ChatMessageDto.cs
│  ├─ ChatStreamEvent.cs / TokenUsage.cs
│  ├─ ToolDefinition.cs / ToolCall.cs / ToolCallResult.cs
│  └─ AgentEvent.cs / AgentRunOptions.cs
├─ Providers/
│  ├─ ProviderRegistry.cs
│  ├─ OpenAiCompatible/{OpenAiCompatibleChatProvider,OpenAiWireModels,StreamParser}.cs
│  └─ DeepSeek/DeepSeekProviderFactory.cs
├─ Agent/
│  ├─ AgentOrchestrator.cs
│  ├─ ToolCallCollector.cs
│  ├─ PlanGuard.cs
│  └─ PromptLibrary.cs
├─ Conversations/
│  ├─ ConversationService.cs
│  ├─ ContextBuilder.cs
│  ├─ TokenEstimator.cs
│  └─ ConversationSummarizer.cs
└─ Tools/
   ├─ ToolRegistry.cs
   ├─ ToolSchemaBuilder.cs
   ├─ ToolArgumentReader.cs
   ├─ ToolContext.cs
   └─ BuiltIn/*.cs
```

## 3. 大模型 Provider 抽象

### 3.1 核心接口

```csharp
public interface IChatModelProvider
{
    string ProviderKey { get; }
    ModelCapabilities Capabilities { get; }
    IAsyncEnumerable<ChatStreamEvent> StreamAsync(ChatRequest request, CancellationToken ct);
}

public sealed record ChatRequest(
    string Model,
    IReadOnlyList<ChatMessageDto> Messages,
    IReadOnlyList<ToolDefinition>? Tools,
    double? Temperature,
    int? MaxTokens,
    ThinkingMode Thinking,
    ReasoningEffort? ReasoningEffort,
    string? UserId);

public sealed record ModelCapabilities(
    bool SupportsToolCalling,
    bool SupportsThinking,
    bool SupportsStrictTools,
    bool SupportsVision,
    int MaxContextTokens);
```

`ChatStreamEvent` 是判别联合（`record` + 派生或 `OneOf` 风格枚举）：

| 事件 | 载荷 | 说明 |
| --- | --- | --- |
| `ContentDelta` | `Text` | 面向用户的文本增量 |
| `ReasoningDelta` | `Text` | 思考增量，仅展示/审计，不回传 |
| `ToolCallStarted` | `Index, Id, Name` | 分片首片 |
| `ToolCallDelta` | `Index, ArgumentsFragment` | 参数分片 |
| `ToolCallsCompleted` | `IReadOnlyList<ToolCall>` | 本轮完整工具调用 |
| `Completed` | `FinishReason, TokenUsage?` | 正常结束 |
| `Failed` | `ProviderError` | 可重试/不可重试 + 错误码 |

### 3.2 Provider 工厂与切换

```csharp
public interface IChatModelProviderFactory
{
    Task<IChatModelProvider> CreateAsync(Guid? modelConfigId, CancellationToken ct);
}

public interface ISecretResolver
{
    Task<string?> ResolveAsync(AiModelConfig config, CancellationToken ct);
}
```

- 工厂流程：读 `AiModelConfigs` → 解析密钥（`ApiKeyEnvVar` 优先，其次 `ApiKeyCiphertext`）→ 按 `ProviderKey` 从 `ProviderRegistry` 取构造器 → 用 `IHttpClientFactory` 命名客户端创建实例。
- 实例缓存键：`configId + config.Version + baseUrl + model`；配置更新后自动失效。
- 业务代码只依赖 `IChatModelProviderFactory`；全仓库禁止出现 `if (provider == "deepseek")` 之类的分支。
- `ProviderRegistry` 显式注册，不做反射扫描：

```csharp
registry.Register("deepseek",           cfg => new OpenAiCompatibleChatProvider(cfg, http, WireDialect.DeepSeek));
registry.Register("openai-compatible",  cfg => new OpenAiCompatibleChatProvider(cfg, http, WireDialect.OpenAi));
// "fake" 由测试宿主单独注册，实现位于 HomeAI.TestSupport，不进入生产组合根
```

测试用 `ScriptedChatModelProvider` 放在 `HomeAI.TestSupport`，生产代码不引用。

### 3.3 DeepSeek 接入细节（依据官方 API 文档）

| 项 | 实现 |
| --- | --- |
| Endpoint | `POST {BaseUrl}/chat/completions`，默认 `https://api.deepseek.com` |
| 鉴权 | `Authorization: Bearer <key>` |
| 模型 | 配置驱动（官方当前为 `deepseek-flash`、`deepseek-v4-pro`），代码不硬编码 |
| 流式 | `stream=true`；SSE `data: {...}`，以 `data: [DONE]` 结束；最后一个 chunk 带 `usage` |
| 工具 | `tools: [{type:"function", function:{name, description, parameters}}]`；`tool_choice: "auto"` |
| 思考模式 | 显式发送 `thinking: {"type":"disabled"}` 或 `{"type":"enabled"}`；**禁止省略**（省略时默认开启思考） |
| 推理强度 | `reasoning_effort`: `low/high/max`（`none` 关闭）；仅思考模式生效 |
| 思考模式限制 | `tool_choice` 不能用 `required`/指定工具（400）；`temperature` 不生效；`top_p` 被固定 |
| strict 工具 | Beta，需 `base_url=https://api.deepseek.com/beta`；所有 object 属性必须 `required` 且 `additionalProperties=false`，不支持 `minLength`/`maxItems` 等 → **默认不启用** |
| 历史回传 | 不回传 `reasoning_content`；只回传 `content`、`tool_calls`、`tool` 消息 |
| 完成原因 | `stop/length/content_filter/tool_calls/insufficient_system_resource/aborted` |
| 错误映射 | 401 → `ai.unauthorized`（提示配置错误，不回显 key）；429 → `ai.rate_limited`（退避）；5xx/`insufficient_system_resource` → `ai.provider_unavailable`（可重试）；400 → `ai.bad_request` |

请求构造规则：

1. `messages` 顺序必须合法：`system` → `user` → `assistant(tool_calls)` → `tool`（每个 `tool_call_id` 必须有对应结果）。
2. 工具调用后立即回填 `role=tool`，同一轮多个调用必须全部回填后再发起下一次请求。
3. 工具参数非法 JSON 时，仍回填一条 `role=tool` 的错误结果，让模型自我修正，而不是中断。
4. 单次请求 `max_tokens` 默认 1024（对话），计划类 2048；上下文超限时先裁剪历史。
5. 取消：`CancellationToken` 贯穿 `HttpClient` 与 SSE 读取；客户端断开时 200ms 内停止。

### 3.4 两种运行预设

| 预设 | Thinking | Temperature | 用途 |
| --- | --- | --- | --- |
| `fast`（默认） | disabled | 0.2 | 设备控制、工具调用、日常问答（低延迟、参数稳定） |
| `deep` | enabled | 忽略 | 复杂规划、解释、故障分析（不支持强制工具调用） |

模型配置中可覆盖；前端「深度思考」开关映射到 `deep`，并在 UI 明示「深度模式不保证立即调用工具」。

## 4. 工具注册与调用机制

### 4.1 工具契约

```csharp
public interface IAgentTool
{
    ToolDefinition Definition { get; }
    Task<ToolCallResult> ExecuteAsync(ToolContext context, JsonElement arguments, CancellationToken ct);
}

public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonObject ParametersSchema,
    bool IsReadOnly,
    bool RequiresConfirmation,
    TimeSpan Timeout);

public sealed record ToolContext(
    Guid? ConversationId,
    Guid HomeId,
    ActorType Actor,
    string? ActorId,
    string CorrelationId);

public sealed record ToolCallResult(bool Ok, JsonNode? Data, ToolError? Error, ToolMeta? Meta);
```

### 4.2 注册与校验

- `ToolRegistry` 在 `Api` 启动时显式注册内置工具；重名直接启动失败。
- 提供给模型的 `tools` 只包含 `Enabled` 且与当前模型能力兼容的工具（例如 `SupportsToolCalling=false` 时整体不传工具，提示用户切换模型）。
- 参数校验顺序：
  1. 工具名白名单；
  2. JSON 可解析、大小 ≤ 128KB；
  3. `required` 字段存在且类型正确；
  4. 枚举/范围/长度校验（`ToolArgumentReader`）；
  5. 未知字段拒绝（`additionalProperties=false` 语义在服务端强制执行）；
  6. 设备归属与权限校验（工具内部）；
  7. 超时控制（`CancellationTokenSource` + `Timeout`）。
- 校验失败返回 `tool.invalid_arguments`，附「哪个字段、期望什么」，便于模型重试；连续 2 次同类失败则中止并告知用户。

### 4.3 内置工具清单

| 工具 | 类型 | 参数 | 依赖 |
| --- | --- | --- | --- |
| `GetHomeStatus` | 读 | 无（可选 `includeOffline`） | `IHomeStatusProvider` |
| `GetDeviceList` | 读 | `roomId?`, `deviceType?`, `onlineOnly?`, `limit?` | `IDeviceQueryService` |
| `GetDeviceStatus` | 读 | `deviceId` 或 `deviceName`（二选一） | `IDeviceQueryService` |
| `ControlDevice` | 写 | `deviceId/deviceName`, `capability`, `action`, `parameters` | `IDeviceControlHub` |
| `ControlDevices` | 写 | `actions[]`（每项同 `ControlDevice`） | `IDeviceControlHub.ExecutePlanAsync` |
| `ExecuteScene` | 写 | `sceneId` 或 `sceneName` | `ISceneService` |
| `GetSceneList` | 读 | 无 | `ISceneService` |
| `GetAutomationList` | 读 | `enabledOnly?` | `IAutomationQueryService` |
| `GetEnvironment` | 读 | `roomId?` | `IEnvironmentService` |
| `GetUserPreferences` | 读 | `memberId?`, `keys?` | `IUserPreferenceService` |

设计约束：

- `ControlDevices` 是在 AGENTS.md 要求的 9 个工具之外新增的第 10 个工具，用于承载「多设备任务必须先生成可验证的执行计划」；要求的 9 个工具全部实现。
- `ControlDevice` 一次只允许一个设备一个能力组（如同时设置亮度+色温属于同一 `light` 命令组，允许）。
- `ControlDevices` 只允许 ≤ 10 步；必须生成 `ExecutionPlan` 并由 `IPlanValidator` 校验；任一步校验失败整单拒绝。
- 读取工具统一截断：列表 50 条、字段 2KB、结果总 16KB，并在 `meta.truncated=true`。
- 设备引用支持名称模糊匹配，但必须在返回中明确实际匹配到的 `deviceId` 与名称，避免误操作。

## 5. Agent 编排循环

```
AgentOrchestrator.RunAsync(request)
  ├─ 载入会话、构建上下文（IContextBuilder）
  ├─ for iteration in 1..6
  │    ├─ provider.StreamAsync
  │    │    ├─ ContentDelta/ReasoningDelta → 输出 AgentEvent 并累计
  │    │    └─ ToolCallsCompleted → 得到 calls[]
  │    ├─ if calls 为空 → 正常结束
  │    ├─ PlanGuard 预检（危险操作/多设备/参数规模）
  │    ├─ 执行工具（读并行、写串行）
  │    │    └─ 每个调用写 ToolInvocations + 输出 tool_result 事件
  │    ├─ 回填 assistant(tool_calls) + tool 消息到上下文
  │    └─ 达到 MaxToolCallsPerTurn（8）→ 本轮拒绝剩余调用并说明
  ├─ 轮次耗尽 → 追加一次「禁止工具，直接总结」调用（thinking=disabled）
  └─ 落库最终消息与 usage
```

实现要点：

- **幂等短路**：同一轮内 `(toolName, normalizedArgs)` 重复时复用上次结果并附 `meta.cached=true`；跨轮不缓存写操作。
- **因果顺序**：写操作严格按模型返回顺序执行；读操作可并行（最多 4 并发）。
- **失败处理**：单工具失败不终止整个对话，结果回填给模型；若连续失败 ≥ 3 次或涉及安全拒绝，直接结束并向用户说明。
- **确认流**：`PlanGuard` 判定需要确认时，不执行工具，输出 `confirmation_required` 事件，保存待确认计划（内存 + 60s TTL）；用户确认后以 `ActorType.User` 重新提交同一计划，执行前再次校验。确认接口为 `GET /api/confirmations/{token}` 与 `POST /api/confirmations/{token}/confirm|reject`；重复确认返回已有结果，不重复执行，拒绝不产生设备命令。
- **取消**：所有层级传递 `CancellationToken`；取消不写「成功」记录，工具审计标记 `Cancelled`。
- **不自动切换模型**：Provider 失败不静默切到另一个模型，避免行为不可预期；返回明确错误并建议在 UI 切换。

## 6. 上下文与记忆

### 6.1 系统提示结构（`PromptLibrary`）

1. **角色与边界**：家庭 AI 管家；只通过工具操作设备；不编造设备与状态；不确定时先查询。
2. **工具使用规范**：查询优先、写入前校验、批量任务用计划、危险能力需确认、失败如实报告。
3. **输出规范**：中文、简洁；执行类回答必须包含「实际结果」；失败说明影响范围与建议。
4. **安全策略**：门锁/灶具默认拒绝；夜间/离家模式有额外限制；不得绕过确认。
5. **当前环境**（由 `ContextBuilder` 注入）：时间、时区、家庭快照、设备摘要（最多 40 个）、用户偏好。

### 6.2 上下文预算

| 项 | 预算 |
| --- | --- |
| 系统提示（含家庭快照） | ≤ 3k tokens |
| 最近历史 | 12 条消息且 ≤ 6k tokens |
| 摘要 | ≤ 800 tokens |
| 工具结果 | 单条 ≤ 2k tokens，本轮累计 ≤ 4k |
| 预留输出 | 1k tokens |

估算：`TokenEstimator` 中文按 1 字符 ≈ 0.6 token、英文按 4 字符 ≈ 1 token，偏保守；超预算时按「工具结果 → 历史 → 摘要」顺序裁剪。

### 6.3 摘要与记忆

- 每累计 24 条消息触发滚动摘要，更新 `Conversations.Summary` 与 `SummarizedThroughSeq`；摘要使用 `fast` 预设、`max_tokens=400`，失败不阻塞对话（下次重试）。
- Phase 5 的 `MemoryFacts` 只注入与当前意图相关的 ≤ 5 条（按标签/最近使用），并标注「可能过时」。
- 会话记录保存 `reasoning_content` 仅用于「决策过程查看」，绝不回传模型。

## 7. 结果验证与「不假装成功」

1. 工具返回值是唯一事实来源：设备命令返回 `Succeeded / Unverified / Failed / Rejected / Timeout / Offline`。
2. `Unverified` 必须转述为「命令已下发，但未确认达到目标状态」，不得说「已完成」。
3. 多设备计划返回逐步骤结果，部分失败时明确列出成功/失败设备。
4. 每次工具完成后，`ExecutionVerifier` 对比工具声明的期望（设备/能力/动作/值）与实际返回状态；差异写入 `ToolInvocations.ResultJson`，追加到对话，并通过 `verification` SSE 事件提示。
5. 禁止在无工具调用的情况下声称已控制设备：`AgentOrchestrator` 检测到「回复包含完成语义但本轮无写工具调用」时，追加提示或标记 `ai.unverified_claim`。
6. `SuggestionService` 基于确定性规则（燃气告警、夜间门锁、离家灯光、离线设备、门窗开启、低电量）生成主动建议；不依赖模型在线，支持 10 分钟内忽略。接口：`GET /api/suggestions`、`POST /api/suggestions/{id}/dismiss`。
7. 决策时间线 `GET /api/conversations/{id}/timeline` 汇总模型、上下文、消息原文/思考、工具参数、结果与验证差异；前端在会话记录页按时间展示，不返回密钥。

## 8. 错误与可观测性

| 错误码 | 场景 | 用户可见信息 |
| --- | --- | --- |
| `ai.not_configured` | 无默认模型配置 | 请先在「AI 模型管理」配置并启用 |
| `ai.unauthorized` | 401/密钥无效 | 模型鉴权失败，请检查密钥 |
| `ai.rate_limited` | 429 | 模型服务繁忙，已重试 N 次 |
| `ai.provider_unavailable` | 5xx/资源不足 | 模型服务暂时不可用 |
| `ai.context_too_long` | 超上下文 | 已自动裁剪仍超限，请新建会话 |
| `ai.iteration_limit` | 超过 6 轮 | 任务过于复杂，已停止并给出当前进展 |
| `tool.invalid_arguments` | 参数不合法 | 模型参数错误（重试中/已停止） |
| `tool.not_found` | 未知工具 | 内部错误（记录审计） |
| `tool.timeout` | 工具超时 | 操作超时，请重试 |
| `tool.safety_denied` | 安全策略拒绝 | 该操作需要确认或不被允许 |
| `device.offline` | 设备离线 | 设备离线，未执行 |

日志字段（结构化）：`ConversationId`、`Iteration`、`ProviderKey`、`Model`、`PromptTokens`、`CompletionTokens`、`ToolName`、`ToolCallId`、`DurationMs`、`Status`、`CorrelationId`。不记录对话全文与密钥。

## 9. 测试策略（详见 TEST_PLAN）

- **契约测试**：`ChatRequest` → DeepSeek JSON 的快照测试（含 thinking、tools、tool_choice、stream_options）。
- **流解析**：录制/构造 SSE 片段，覆盖工具分片、乱序、截断、`[DONE]`、usage。
- **编排**：`ScriptedChatModelProvider` 驱动 0/1/N 次工具调用、重复调用、超限、工具失败、取消、确认流。
- **工具**：每个工具的参数校验表 + 结果结构；不触达真实设备（用假 Hub）。
- **上下文**：预算裁剪、摘要触发、角色顺序合法性。
- **集成**：`WebApplicationFactory` + 虚拟设备，断言「用户说关灯 → 虚拟灯真实关闭 → 回复包含真实结果」。
- 所有测试禁用真实网络；CI 中 `DEEPSEEK_API_KEY` 缺失也必须全部通过。

## 10. 实现状态（F2-01 / F2-02 / F2-03）

已完成：

- `IChatModelProvider`、`ChatRequest`、`ChatStreamEvent`、`ModelCapabilities` 契约。
- `OpenAiCompatibleChatProvider`：DeepSeek / OpenAI 兼容方言，`POST {BaseUrl}/chat/completions`。
- 请求体：`stream=true`、`stream_options.include_usage=true`、`tool_choice=auto`、DeepSeek `thinking` 显式开关；思考模式省略 `temperature` 并发送 `reasoning_effort`。
- 历史消息永不回传 `reasoning_content`。
- SSE 解析：文本/思考增量、`[DONE]`、按 `index` 聚合工具参数分片、usage 与 finish_reason。
- 错误映射：401/403、400/404/422、402、429、5xx；429/5xx 在首 token 前最多重试 2 次（可配置退避）。
- `ChatModelProviderRegistry` + `ChatModelProviderFactory`：显式注册、未知 Provider/缺失密钥/禁用配置均有明确错误；密钥优先环境变量。
- `AiModelConfigStore`：从数据库读取默认或指定配置，映射思考模式与推理强度。
- 工具框架：`IAgentTool` / `IToolRegistry`、JSON Schema 构造、参数读取与校验、超时与错误映射。
- 10 个家庭工具：`GetHomeStatus`、`GetDeviceList`、`GetDeviceStatus`、`ControlDevice`、`ControlDevices`、`ExecuteScene`、`GetSceneList`、`GetAutomationList`、`GetEnvironment`、`GetUserPreferences`。
- `AgentOrchestrator`：多轮循环、流式透传、工具调用聚合、结果回填、重复调用短路、轮次/调用上限、失败事件与取消。
- 会话与上下文：`ConversationStore`（SQLite）、`ConversationService`、`ContextBuilder`（系统提示、摘要、最近消息、预算裁剪）、`TokenEstimator`、`ModelConversationSummarizer`。
- 对话 API：`POST /api/chat/messages/stream`（SSE，delta/tool_call/tool_result/done/error）、会话列表/详情/历史、模型配置 CRUD（密钥掩码）。

尚未实现（按计划）：

- 场景动作种子与自动化引擎（F4）；当前场景工具可执行已绑定动作。
- 密文密钥解密（DataProtection）。
- Agent 轮次上限后的收尾总结调用、读工具并行。

## 11. 演进预留

| 能力 | 预留方式 |
| --- | --- |
| 多模型并行/投票 | `IChatModelProviderFactory` 可按 ID 创建多个实例 |
| 工具权限分级 | `ToolContext.Actor` + `ISafetyPolicy`，无需改工具实现 |
| 语音入口 | 复用 `IConversationService`，入口只做 ASR/TTS |
| 多模态 | `ChatMessageDto` 预留 `ContentParts`，Provider 能力标志控制 |
| 长期记忆 | `MemoryFacts` + `IMemoryService`，注入策略独立于编排循环 |
| 流式工具参数 | `ToolCallDelta` 已按 index 聚合，可直接展示进度 |
