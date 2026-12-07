# 家庭 AI 管家系统（HomeAIManager）

面向家庭环境的 AI Agent：自然语言对话、意图理解、受控工具调用、虚拟设备、场景与确定性自动化。
架构与阶段规划见 `AGENTS.md` 与 `docs/`。

## 当前状态

- **Phase 1 已完成**：
  - F1-01 解决方案骨架与工程规范
  - F1-02 Shared 内核（Result / 异常 / 时钟 / ID / 事件契约）
  - F1-03 Domain 模型 + EF Core/SQLite 迁移 + 首启种子
  - F1-04 Serilog 日志 / 关联 ID / ProblemDetails 异常处理
  - F1-05 Vue 3 管理后台骨架（12 个页面 + 真实健康/适配器数据）
  - F1-06 测试基础设施（临时目录、测试宿主、AI Provider 契约与脚本 Provider）
  - F1-07 Phase 1 验收与 CI 脚本
- 下一步：**Phase 2 — DeepSeek 接入与 AI Agent**
  - F2-01/F2-02 已完成：OpenAI 兼容 Provider、DeepSeek 流式解析、工具分片、重试与错误映射
  - F3-01 已完成：统一能力目录、参数校验、安全策略
  - F3-02 已完成：设备状态存储、控制中枢、执行后验证、幂等、审计与执行计划
  - F2-03 已完成：工具注册表、JSON Schema、10 个家庭工具（DI 激活待 F2-06）
  - F2-04 已完成：Agent 多轮工具调用循环与失败/上限处理
  - F2-05 已完成：会话持久化、上下文构建、token 预算与摘要
  - F2-06 后端与对话页已完成：SSE 对话、会话接口、模型 CRUD、流式聊天 UI
  - F3-03 已完成：虚拟家庭 53 个设备、故障注入、状态事件
  - F2 已完成：Provider、工具、Agent、会话上下文、对话/模型/记录页
  - F3-01~F3-06 已完成：能力、控制中枢、虚拟家庭、设备入库/API/WS/页面、HA 实体覆盖与 WebSocket 订阅
  - F3-07 部分完成：HA 连通、鉴权、275 个实体映射与故障演练通过；可控实体均离线，服务调用成功路径待补测（见 `docs/HA_INTEGRATION_REPORT.md`）
- F4 已完成：场景/自动化 CRUD 与编辑 UI、条件求值、自动化引擎、执行记录（触发快照/条件结果）、
  ScheduledJobs 持久化与重启恢复、冲突策略（Skip/Override/Queue）、场景触发器
- F5-01 已完成：家庭状态聚合（2s 缓存、缺失状态标记 Unknown）、房间/全局指标、环境视图；
  `GET /api/home/status`、`GET /api/home/environment` 与 Dashboard 展示
- F5-02 已完成：成员 CRUD、显式/推断偏好、长期记忆（置信度/来源）、偏好与记忆注入系统提示、
  家庭管理页
- F5-03 已完成：`PlanGuard` 多设备写入守卫、危险操作 `confirmation_required`、
  60s 一次性确认令牌（`/api/confirmations/{token}/confirm|reject`）、对话确认弹窗
- F5-04 已完成：`ExecutionVerifier` 期望/实际比对、差异写入对话与 `ToolInvocations`、
  `verification` SSE、工具调用记录页；确定性主动建议（`/api/suggestions`）与 Dashboard 建议卡片
- F5-05 已完成：决策时间线（模型/上下文/消息原文/思考/工具参数/结果/验证差异）、
  会话记录页时间线视图
- F6-01 已完成：回家/离家/观影/就寝/起床、自动化联动、安防门锁、厨房油烟/燃气灶、
  AI 工具调用真实结果等端到端场景测试
- F6-02 已完成：离线/命令超时/HA 未配置与断线/模型 429 与超时/SQLite 锁降级、定时任务重启恢复；
  前端增加全局错误边界
- F6-03 自动化部分完成：1000 状态事件 P95 测试、50 并发对话流、WebSocket 慢客户端有界缓冲、
  soak 脚本；24h 长跑待执行（见 `docs/PERFORMANCE_AND_SOAK.md`）；下一步 **F6-04 发布与运维**
- F3-07 部分完成（HA 已连通；服务调用成功路径待可控实体上线）
- Home Assistant 接口已预埋：统一 `IDeviceAdapter`、REST 健康检查、实体发现、状态读取、能力命令映射。
  - 配置与验证步骤见 `docs/HOME_ASSISTANT_SETUP.md`
  - 当前状态流为轮询；WebSocket 订阅与设备入库在 Phase 3
- 虚拟设备适配器在 Phase 3 实现，所有功能可在无真实硬件时测试。

## 环境要求

- .NET SDK 10.0.402（`global.json` 固定，允许 latestFeature 前滚）
- Node.js 22+ / npm 10+（前端在 Phase 1 F1-05 建立）
- 可选：VMware + Home Assistant OS（Phase 3 联调）

## 快速开始（后端）

```powershell
dotnet tool restore
dotnet build HomeAIManager.sln
dotnet run --project src/HomeAI.Api
```

- 地址：http://localhost:5080
- 健康检查：
  - `GET /health/live`（进程存活）
  - `GET /health/ready`（数据库可连接）
- 家庭状态：
  - `GET /api/home/status?homeId=...`（2s 缓存的家庭/房间快照）
  - `GET /api/home/environment?homeId=...&roomId=...`（环境视图）
- 成员与记忆：
  - `GET/POST/PUT/DELETE /api/members`
  - `GET/PUT/DELETE /api/preferences`
  - `GET/POST/DELETE /api/memory`
- 危险操作确认：
  - `GET /api/confirmations/{token}`
  - `POST /api/confirmations/{token}/confirm`
  - `POST /api/confirmations/{token}/reject`
- 验证与建议：
  - `GET /api/tool-invocations?conversationId=...&limit=...`
  - `GET /api/suggestions?homeId=...`
  - `POST /api/suggestions/{id}/dismiss?homeId=...`
- 决策时间线：
  - `GET /api/conversations/{conversationId}/timeline`
- 适配器：
  - `GET /api/adapters`（已注册适配器）
  - `GET /api/adapters/homeassistant/health`（连通性/令牌状态）
  - `GET /api/adapters/homeassistant/devices`（只读实体发现）
- 数据库：`src/HomeAI.Api/data/homeai.db`（首次启动自动迁移并写入 1 个家庭、11 个房间、8 个内置场景）
- 日志：控制台 + `src/HomeAI.Api/logs/homeai-YYYYMMDD.log`（保留 14 天）
- 每个请求返回 `X-Correlation-Id`；错误统一为 `application/problem+json`（含 `code`、`correlationId`、`traceId`）
- 配置：`src/HomeAI.Api/appsettings.json`；密钥使用环境变量，不写入仓库
- HA 接入：见 `docs/HOME_ASSISTANT_SETUP.md`（安装完成后只需改 `BaseUrl` 与 `HA_TOKEN`）

## 测试

测试采用 xUnit v3 + Microsoft.Testing.Platform（`global.json` 已启用新的 `dotnet test` 体验）。
由于当前 SDK 对同一解决方案内多个 MTP 项目存在握手缺陷，**按项目执行**：

```powershell
dotnet test --project tests/HomeAI.UnitTests/HomeAI.UnitTests.csproj
dotnet test --project tests/HomeAI.IntegrationTests/HomeAI.IntegrationTests.csproj
```

或直接：

```powershell
./scripts/build.ps1
./scripts/test.ps1
```

`test.ps1` 会依次运行后端单元测试、集成测试、前端 typecheck 与 Vitest。
当前基线：178 个后端单元测试、48 个集成测试、7 个前端测试。

前端：

```powershell
cd web
npm install
npm run dev          # http://localhost:5173（代理 /api、/health、/ws 到 5080）
npm run typecheck
npm run test:unit
npm run build
```

测试不使用真实网络、不需要 DeepSeek API Key 或 Home Assistant。

## 目录结构

```
src/
  HomeAI.Shared/                  Result、异常、时钟、ID、事件契约
  HomeAI.Domain/                  实体、枚举（无 EF/HTTP 依赖）
  HomeAI.Infrastructure/          DbContext、EF 配置、迁移、种子
  HomeAI.Devices/                 设备与能力抽象、控制中枢（Phase 3）
  HomeAI.Devices.Virtual/         虚拟设备适配器（Phase 3）
  HomeAI.Devices.HomeAssistant/   HA REST + WebSocket 适配器（Phase 3）
  HomeAI.HomeState/               家庭状态、环境、偏好（Phase 5）
  HomeAI.Automation/              场景与自动化引擎（Phase 4）
  HomeAI.Ai/                      Provider 抽象、Agent、工具（Phase 2）
  HomeAI.Api/                     ASP.NET Core 宿主
tests/
  HomeAI.TestSupport/             假时钟、临时 SQLite、后续测试替身
  HomeAI.UnitTests/               纯逻辑测试
  HomeAI.IntegrationTests/        数据库与端到端测试
web/                             Vue 3 前端（12 个管理页面 + 健康/适配器仪表盘）
docs/                            架构、数据库、AI、设备、自动化、测试计划
```

## 文档

- `docs/ARCHITECTURE.md`
- `docs/DEVELOPMENT_PLAN.md`
- `docs/DATABASE_DESIGN.md`
- `docs/AI_AGENT_DESIGN.md`
- `docs/DEVICE_DESIGN.md`
- `docs/AUTOMATION_DESIGN.md`
- `docs/TEST_PLAN.md`
- `docs/HOME_ASSISTANT_SETUP.md`
