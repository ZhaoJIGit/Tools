# 性能与长稳（F6-03）

## 1. 自动化检查

集成测试中的 `Performance` 集合默认串行运行：

- `Thousand_device_events_p95_under_100ms`：1000 个设备状态事件经过 `DeviceStateStore + RealtimeHub` 广播，P95 < 100ms。
- `Slow_websocket_client_buffer_is_bounded`：慢客户端只保留最近 500 条消息，避免内存无限增长。
- `Fifty_concurrent_chat_streams_complete_without_errors`：50 个并发对话流全部完成，无 `error` 事件。

运行：

```powershell
dotnet test --project tests/HomeAI.IntegrationTests/HomeAI.IntegrationTests.csproj `
  --filter "FullyQualifiedName~Performance"
```

## 2. 24h 长跑

前置：后端已启动（建议启用虚拟设备与 HA），前端不要求。

```powershell
.\scripts\soak.ps1 -Minutes 1440 -RequestsPerSecond 5
```

脚本会持续请求 `/api/home/status`，输出：

- 请求数、错误数
- 平均/P95 延迟
- `HomeAI.Api` 进程工作内存变化

建议每小时记录一次，观察：

1. P95 是否持续 < 100ms。
2. 内存是否持续单向增长（WAL/日志文件是否异常膨胀）。
3. `logs/homeai-*.log` 是否刷屏（重点关注 HA WebSocket 重连、设备发现失败）。
4. 若 HA 在线，确认事件延迟与离线设备噪声可接受。

## 3. 1000 状态事件/分钟

- 虚拟设备：可通过虚拟设备适配器批量写入状态（当前控制台接口有限，后续可补注入 API）。
- HA：实际设备状态变化自然产生事件；也可用 HA 自动化高频更新测试实体。
- 观测方式：日志中 `device.state` 广播与 SSE/WebSocket 推送；P95 以集成测试与 soak 脚本为准。

## 4. 当前结论

自动化性能/并发测试已通过；24h 实跑需要在目标机器上执行并记录。F6-03 标记为**自动化部分完成，长跑待执行**。
