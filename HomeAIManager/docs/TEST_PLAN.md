# 测试计划（TEST_PLAN）

> 目标：每个阶段都能在**无真实硬件、无 Home Assistant、无 DeepSeek 网络**的条件下完成验证。
> 参考：`AGENTS.md` 第十节、`DEVELOPMENT_PLAN.md` 各任务 DoD。

## 1. 测试分层

当前基线（Phase 4 部分）：**133 个后端单元测试、19 个集成测试、7 个前端测试**，全部通过。

| 层 | 项目 | 范围 | 运行时间目标 |
| --- | --- | --- | --- |
| 单元测试 | `HomeAI.UnitTests` | 纯逻辑：条件求值、校验器、计划校验、流解析、上下文裁剪、聚合计算、AI Provider 契约 | < 10s |
| 组件测试 | `HomeAI.UnitTests`（带桩） | 控制中枢 + 虚拟适配器、工具注册、Provider 映射 | < 20s |
| 集成测试 | `HomeAI.IntegrationTests` | `WebApplicationFactory` + 真实 SQLite 临时库 + 虚拟设备 + 脚本化模型 | < 60s |
| 前端测试 | `web`（Vitest） | store、API 客户端、路由、关键组件渲染 | < 20s |
| 端到端（Phase 6） | Playwright（可选） | 浏览器真实操作对话与控制设备 | 手动/夜间 |
| 人工联调 | `F3-07` | 真实 HA、真实 DeepSeek（低频、由人执行） | 按需 |

## 2. 工具与依赖

| 用途 | 选择 | 说明 |
| --- | --- | --- |
| 测试框架 | xUnit v3 | 与 .NET 10 兼容；`[Fact]/[Theory]` |
| 断言 | xUnit 内置断言 + 少量自定义 helper | 不引入 FluentAssertions（v8 起商用许可限制） |
| 集成宿主 | `Microsoft.AspNetCore.Mvc.Testing` | `WebApplicationFactory<Program>` |
| 数据库 | SQLite 临时文件（非 EF InMemory） | 接近生产行为（事务/约束/WAL） |
| HTTP 桩 | 自定义 `HttpMessageHandler` | 零额外依赖，精确断言请求体 |
| WS 桩 | 进程内 Kestrel 假 HA（`/api/websocket`） | 验证认证/订阅/重连 |
| 前端 | Vitest + @vue/test-utils + happy-dom | 不跑真实浏览器 |
| 覆盖率 | `Microsoft.Testing.Extensions.CodeCoverage`（F1-06 后接入） | 仅收集，不强制 CI 阈值以外的卡点 |

不引入：Testcontainers（无 Docker）、Moq/NSubstitute（手写桩更可控且避免过度 mock）。

## 3. 测试替身

| 替身 | 行为 |
| --- | --- |
| `FakeClock` | 可推进的 `IClock`，所有时间相关逻辑必须使用它 |
| `ScriptedChatModelProvider` | 按队列返回 `ChatStreamEvent`：文本、工具调用分片、错误、取消 |
| `StubHttpMessageHandler` | 记录请求、返回预设响应/异常/延迟 |
| `InMemoryDeviceStateStore` | 与真实实现同语义，便于断言事件 |
| `FakeDeviceAdapter` | 可配置成功/失败/超时/离线，记录调用次数与参数 |
| `VirtualWorldBuilder` | 用种子数据构建小型虚拟家庭，供集成测试 |
| `RecordingEventBus` | 记录发布的事件，供断言顺序 |
| 假 HA 服务 | REST 桩 + WS 服务，覆盖 `auth_required/auth_ok/auth_invalid`、`subscribe_entities`、断线 |

原则：**不 mock 被测模块自身的核心逻辑**；只替换外部边界（网络、时间、ID、数据库）。

## 4. 关键测试设计

### 4.1 AI / Provider

- 请求映射快照：模型、`thinking.type`、`tool_choice=auto`、`stream_options.include_usage`、`tools` schema、消息顺序。
- SSE 解析：正常文本流、工具调用分片（首片 id/name，后续 arguments）、多工具并发分片、`[DONE]`、空行、截断 JSON、超长行。
- 错误映射：401/429/500/`insufficient_system_resource`/超时/取消；重试次数与退避（用假时钟，不真实等待）。
- 不回传 `reasoning_content`：构造带思考内容的请求，断言 wire 中不存在该字段。
- 上下文：超预算裁剪顺序、摘要触发、角色顺序（tool 必须紧跟 assistant）、工具结果截断。
- 编排：0/1/N 次工具调用；重复调用短路；超过 8 个调用；超过 6 轮收尾；工具连续失败；确认流；取消 500ms 内生效。
- 不假装成功：工具返回 `Unverified` 时，最终回复必须包含「未确认」语义（断言关键词）且不含「已完成」。

### 4.2 设备与适配器

- 能力校验：每个能力的下界、上界、越界、错误类型、未知字段。
- 控制中枢：离线/超时/拒绝/成功后验证失败/幂等命中/并发同设备。
- 执行计划：空计划、超过 10 步、非法步骤、条件引用不存在能力、含门锁需确认。
- 虚拟适配器：全能力设置、clamp、传感器只读拒绝、故障注入、事件顺序。
- HA REST：请求 URL/方法/Token/服务参数正确；`brightness_pct` 与 `volume_level` 转换；错误码映射。
- HA WS：认证失败断开、订阅增量 a/c/r 合并、乱序 `id`、断线重连后全量对账、重复事件不重复触发自动化。
- 多适配器：同一 ExternalId 冲突时启动失败。

### 4.3 场景与自动化

- 条件真值表：每个节点 × 真/假/Unknown；嵌套 `all/any/not`；跨午夜 `time_window`。
- `for-duration`：固定时钟 4.999/5.000/5.001s；中断取消。
- 冷却/去重/熔断：窗口边界与计数。
- 冲突仲裁：优先级高/低/相等 × 三种策略 × 手动命令。
- 调度：持久化、重启恢复、超时未执行标记、DST 场景（用固定时区）。
- 场景：部分离线、失败继续/中断、嵌套 3 层、循环引用拒绝。
- 端到端：雷达 + 光照 → 开灯；无模型注册时全部通过。

### 4.4 前端

- store：消息流状态机（loading/streaming/done/error）、取消、错误码映射。
- `useEventStream`：重连、去重、主题过滤。
- 组件：工具调用时间线按状态渲染；设备卡按能力渲染控件；条件树编辑器保存非法值被拦截。
- 构建：`vue-tsc --noEmit` + `vite build` 必须通过。

## 5. 测试数据与隔离

- 集成测试库：`%TEMP%/homeai-tests/{guid}.db`，每个测试类独立；`Dispose` 删除（含 `-wal/-shm`）。
- 每个测试用独立 `HomeId`，避免种子数据互相影响；种子只建房间，不建设备（除显式构建）。
- 时间：全部使用 `FakeClock`；禁止 `Task.Delay` 超过 100ms（超时测试用可注入的超时策略或假时钟）。
- 随机：测试中禁止 `Random` 未设种子；ID 用 `SequentialIdGenerator`。
- 网络：测试启动时注册 `StubHttpMessageHandler` 并断言「所有客户端来自命名工厂」；缺失配置直接失败。
- 并发：并发相关测试使用 `Task.WhenAll` + 明确屏障，不使用 `Thread.Sleep` 猜测时序。

## 6. 需求覆盖矩阵（对照 AGENTS.md 第十节）

| 要求 | 覆盖测试 |
| --- | --- |
| AI 服务调用测试 | Provider 映射、SSE 解析、错误映射、重试（4.1） |
| 工具注册和调用测试 | 注册重名失败、未知工具拒绝、读/写工具执行（4.1、4.3） |
| 参数校验测试 | 工具参数 + 设备能力边界（4.1、4.2） |
| 设备状态测试 | 状态存储、旧事件丢弃、Stale 语义（4.2） |
| 虚拟设备控制测试 | 全能力 + 故障注入（4.2） |
| 场景执行测试 | 执行计划、部分失败、嵌套、防环（4.3） |
| 自动化触发测试 | 四类触发器 + for-duration（4.3） |
| 多条件判断测试 | 条件树真值表（4.3） |
| 冲突处理测试 | 优先级与策略矩阵（4.3） |
| HA API 通信测试 | REST + WS 桩（4.2） |
| 设备离线测试 | 控制中枢 + 场景 + 自动化（4.2、4.3） |
| 超时和失败测试 | 适配器超时、模型超时、调度超时（4.1~4.3） |
| 多轮对话测试 | 上下文构建与 20 轮会话（4.1） |
| 多设备任务测试 | `ControlDevices` / 场景计划（4.1、4.3） |

## 7. 命令与 CI

本地：

```powershell
cd D:\1、Projects\9、MyProject\HomeAIManager
dotnet build HomeAIManager.sln -c Release
dotnet test --project tests/HomeAI.UnitTests/HomeAI.UnitTests.csproj
dotnet test --project tests/HomeAI.IntegrationTests/HomeAI.IntegrationTests.csproj

cd web
npm ci
npm run typecheck
npm run test:unit
npm run build
```

测试框架为 xUnit v3 + Microsoft.Testing.Platform，`global.json` 已启用 .NET 10 的新 `dotnet test` 体验。
**注意**：当前 SDK（10.0.402）在 `dotnet test --solution` 同时运行多个 MTP 项目时存在握手缺陷（`InvalidOperationException: 测试应用程序收到了新的握手`），因此脚本与 CI 一律**按项目顺序执行**，不使用 `--solution`。

`scripts/build.ps1` / `scripts/test.ps1` 封装上述命令，CI 顺序：

1. `dotnet restore`（使用锁定版本）
2. `dotnet build -warnaserror`
3. `dotnet test --project`（Unit → Integration）
4. `npm ci && npm run typecheck && npm run test:unit && npm run build`
5. 上传测试结果与覆盖率（不因覆盖率未达标阻断，但下降 > 3% 告警）

CI 环境不设置 `DEEPSEEK_API_KEY`、`HA_TOKEN`；任何测试若尝试真实网络必须失败。

## 8. 质量门槛（每个任务）

| 门槛 | 要求 |
| --- | --- |
| 构建 | 0 error，0 新增 warning（CI 下 warning as error） |
| 单元测试 | 新增逻辑分支覆盖率 ≥ 80%；条件求值/参数校验/计划校验要求边界全覆盖 |
| 集成测试 | 涉及 API/适配器/编排的任务必须新增至少 1 条集成用例 |
| 通过率 | 100%，禁止 `[Skip]` 长期存在（外部依赖未就绪需写明原因与解除条件） |
| 文档 | 接口/配置/迁移/行为变更同步更新 `docs/` |
| 可复现 | 测试不依赖执行顺序，可单独运行、可并行运行 |

## 9. 待人工验证项（无法完全自动化）

| 项 | 阶段 | 说明 |
| --- | --- | --- |
| DeepSeek 真实调用 | F2-06 后 | 每月 1 次人工冒烟，验证模型名称/参数未变；结果记录到 `docs/` 附录 |
| HA 真实联调 | F3-07 | 需要 HAOS 虚拟机与长期令牌 |
| 浏览器端 SSE 长连接 | F2-06 | 手动验证代理/超时/断线提示 |
| 长时间稳定性 | F6-03 | 24h 运行 + 观察内存/句柄 |
| 家庭真实设备 | Phase 7 后 | 当前范围外 |

## 10. 缺陷分级与回归

| 级别 | 定义 | 处理 |
| --- | --- | --- |
| P0 | 数据丢失、错误控制门锁/灶具、命令假成功 | 立即修复，补回归测试 |
| P1 | 对话不可用、设备大面积不可控、自动化误触发 | 当阶段内修复 |
| P2 | 单个能力异常、UI 错误、日志缺失 | 阶段内或下个任务修复 |
| P3 | 文案/样式/非关键体验 | 排队修复 |

每个 P0/P1 修复必须新增一条回归测试，并在提交说明中引用缺陷场景。
