# Home Assistant 联调报告（F3-07）

- 日期：2026-11-18
- 环境：`http://homeassistant.local`（默认 80 端口；IP `192.168.10.53` 也可达）
- 适配器：`Adapters:HomeAssistant:Enabled=true`，令牌通过 `HA_TOKEN` 环境变量注入
- 数据：使用临时 SQLite 数据库，不影响开发库

## 1. 结果摘要

| 项目 | 结果 | 说明 |
| --- | --- | --- |
| 连通性 | 通过 | `GET /api/` → 200，约 11 ms |
| 健康检查 | 通过 | `adapters/homeassistant/health` → `Healthy` / `API running.` |
| 实体发现 | 通过 | 1227 个 HA 状态，映射出 275 个受支持设备 |
| 实体映射 | 基本通过 | Light 38、Outlet 207（含 fan）、Climate 5、Cover 4、MediaPlayer 4、Sensor 17 |
| 鉴权故障演练 | 通过 | 无效令牌 → `Unavailable` / 「Home Assistant 鉴权失败，请检查长期访问令牌」 |
| 不可达故障演练 | 通过 | 错误地址 + 2s 超时 → `Unavailable` / 「Home Assistant 请求超时」 |
| 服务调用实测 | 待设备上线 | 当前所有 `light/switch/climate/cover/media_player` 实体均为 `unavailable`，`lock` 域无实体；无法在不影响现场设备的前提下完成成功写操作 |

## 2. 实体分布

| 域名 | 状态数 | 已映射 |
| --- | --- | --- |
| light | 38 | 38 |
| switch | 206 | 206 |
| fan | 1 | 1（映射为 Outlet） |
| climate | 5 | 5 |
| cover | 4 | 4 |
| media_player | 4 | 4 |
| sensor | 205 | 17（按 device_class/单位过滤） |
| binary_sensor | 18 | 部分 presence/door_state |
| lock | 0 | 0 |
| 其他（button/select/number/event 等） | — | 未映射 |

> 说明：`docs/DEVICE_DESIGN.md` 的域映射表与实现一致；实际 HA 中暂无可用的门锁域实体。
>
> 令牌：首次提供的文本首段不是合法 JWT 头（应以 `eyJ...` 开头），修正首段后鉴权成功。令牌仅通过进程环境变量注入，未写入仓库或配置文件。

## 3. 故障演练

1. **无效令牌**：健康检查返回 `Unavailable`，错误码语义为鉴权失败，未泄露令牌。
2. **HA 不可达**：将 `BaseUrl` 指向不可达地址并设置 2s 超时，返回 `Unavailable` / 请求超时。
3. **离线实体**：发现结果包含离线实体；调用时由控制中枢以 `device.offline` 拒绝，不会假装成功。

## 4. 待完成项

- 将至少一个真实可控实体（light/switch/cover 等）恢复在线后，执行一次 `light.turn_on → 状态验证` 与一次 `lock.lock` 服务调用实测。
- 如需长期启用 HA，请在部署环境设置 `HA_TOKEN`，并保持 `BaseUrl` 与实际端口一致（80 或 `:8123`）。
- 房间映射：当前 HA 实体 `RoomId=null`，后续可通过 `EntityOverrides` 或 HA 区域映射补齐。

## 5. 结论

HA REST 连通、鉴权、实体发现、离线与故障路径已验证；服务调用成功路径受现场实体全部离线限制，F3-07 标记为**部分完成**，待可控实体上线后补测。
