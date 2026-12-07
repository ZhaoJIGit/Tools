# Home Assistant 接入准备（HOME_ASSISTANT_SETUP）

> 目的：HAOS 安装完成后，**只改地址与环境变量**即可接入，无需修改业务代码。
> 当前状态：接口与 REST 适配器已预埋；设备发现尚未写入数据库、控制中枢尚未接入（Phase 3）。WebSocket 实时订阅计划在 F3-06 升级，当前用轮询过渡。

## 1. 安装完成后需要准备两项

1. **HA 地址**：本项目已预置 `http://homeassistant.local`（默认 80 端口）；若使用 IP 或 8123 端口，只改配置中的 `BaseUrl`。
2. **长期访问令牌**：
   - 打开 HA Web → 左下角用户 → 「安全」→「长期访问令牌」→ 创建。
   - 令牌只显示一次，复制后立即保存到环境变量。

## 2. 设置令牌（Windows PowerShell）

```powershell
# 当前会话
$env:HA_TOKEN = "粘贴令牌"

# 永久写入当前用户环境变量（需重启后端进程生效）
setx HA_TOKEN "粘贴令牌"
```

> 令牌不得写入 `appsettings.json`、不得提交到 Git、不得出现在日志中。

## 3. 修改配置

`src/HomeAI.Api/appsettings.json` → `Adapters:HomeAssistant`：

```jsonc
{
  "Adapters": {
    "HomeAssistant": {
      "Enabled": true,                       // 打开
      "BaseUrl": "http://homeassistant.local", // 当前已预置该地址（无需端口）
      "TokenEnvVar": "HA_TOKEN",             // 或用其他环境变量名
      "TimeoutSeconds": 10,
      "PollIntervalSeconds": 5
    }
  }
}
```

也可以不改文件，用环境变量覆盖（推荐部署时使用）：

```powershell
$env:Adapters__HomeAssistant__Enabled = "true"
$env:Adapters__HomeAssistant__BaseUrl = "http://homeassistant.local"
```

## 4. 启动并验证

```powershell
dotnet run --project src/HomeAI.Api
```

```powershell
# 适配器列表
curl http://localhost:5080/api/adapters

# 健康检查：Healthy 表示连通且令牌有效
curl http://localhost:5080/api/adapters/homeassistant/health

# 实体发现（只读，不写数据库）
curl http://localhost:5080/api/adapters/homeassistant/devices
```

预期结果：

- 健康检查：`{"adapterKey":"homeassistant","status":"Healthy","message":"API running."}`
- 发现：返回 `count` 与 `devices`，包含 `externalId`（entity_id）、`name`、`deviceType`、`capabilities`。
- 未启用：`status` 为 `NotConfigured`，且不会发起网络请求。
- 令牌错误：`status` 为 `Unavailable`，`message` 提示鉴权失败。
- HA 不可达：`status` 为 `Unavailable`，`message` 提示无法连接。

## 5. 当前支持的实体映射

| HA 域 | 设备类型 | 能力 |
| --- | --- | --- |
| `light` | Light | power、brightness、color_temperature、color（按 supported_color_modes） |
| `switch` | Outlet | power |
| `fan` | Outlet | power、fan_mode |
| `climate` | Climate | power、target_temperature、hvac_mode、fan_mode、current_temperature |
| `cover` | Cover | power（open/close）、position |
| `media_player` | MediaPlayer | playback、volume |
| `lock` | Lock | lock_state |
| `sensor` | Sensor | temperature / humidity / illuminance（按 device_class 或单位） |
| `binary_sensor` | Sensor | presence、door_state（按 device_class） |

未识别的域或无法映射的实体在发现结果中被静默跳过，不会中断整次发现。

## 6. 当前边界（避免误解）

| 项目 | 状态 |
| --- | --- |
| HA REST 健康检查 | 已实现 |
| 实体发现（只读） | 已实现，未写数据库 |
| 单设备状态读取 | 已实现 |
| 服务调用（能力 → HA 服务） | 已实现 |
| 状态流 | **轮询**（`PollIntervalSeconds`），WebSocket 订阅在 F3-06 |
| 设备入库 / 控制中枢 / 场景 / AI 工具 | 未接（F3-02~F3-04） |
| 断线重连与全量对账 | 未实现（F3-06） |

## 7. 常见问题

| 现象 | 排查 |
| --- | --- |
| `NotConfigured` | 检查 `Enabled=true` 与 `HA_TOKEN` 是否在**同一进程环境**中 |
| `Unavailable` + 鉴权失败 | 令牌无效/已撤销；重新创建长期令牌 |
| 无法连接 | 用浏览器访问 `BaseUrl` 确认可达；检查 HA 防火墙 80/8123 端口；VM 使用桥接网络 |
| `devices` 为空 | HA 中没有受支持域的实体；或实体为 `unavailable` |
| 发现数量过多 | 后续在 `ha.entity_overrides` 中配置隐藏/房间/类型覆盖（F3-05 完整实现） |

## 8. 安全与后续

- 仅在内网开放 HA 端口；不要把 HA 暴露到公网。
- 若使用 HTTPS 自签名证书，后续在 `HomeAssistantOptions` 增加证书校验策略（当前未提供跳过校验开关）。
- F3-06 将把 `WatchAsync` 从轮询替换为 `/api/websocket` 的 `subscribe_entities`；`IDeviceAdapter` 契约不变，业务层无需修改。
- F3-05 将把发现结果按 `(HomeId, AdapterKey, ExternalId)` 幂等写入 `Devices` 表，并建立房间映射。
