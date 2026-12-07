# 设备与适配器设计（DEVICE_DESIGN）

> 目标：一套统一设备模型同时支撑虚拟设备与 Home Assistant 真实设备；切换平台不修改场景、自动化与 AI 代码。
> 相关：`ARCHITECTURE.md` §6.2、`AI_AGENT_DESIGN.md` §4、`AUTOMATION_DESIGN.md`。

## 1. 统一设备模型

```csharp
public sealed record DeviceDescriptor(
    Guid Id,
    Guid HomeId,
    Guid? RoomId,
    string Name,
    DeviceType DeviceType,
    string Brand,
    string AdapterKey,
    string ExternalId,
    bool Enabled,
    IReadOnlyList<CapabilityDescriptor> Capabilities,
    IReadOnlyDictionary<string, string>? Attributes);

public sealed record CapabilityDescriptor(
    Capability Capability,
    bool Writable,
    string ValueType,          // bool | int | double | string | object
    double? Min, double? Max,
    string? Unit,
    IReadOnlyList<string>? AllowedValues);

public sealed record DeviceStateSnapshot(
    Guid DeviceId,
    bool Online,
    IReadOnlyDictionary<Capability, CapabilityValue> Values,
    DateTimeOffset UpdatedAt,
    string Source,
    bool Stale);
```

- `DeviceId`（Guid）是系统内唯一标识；`ExternalId` 是适配器标识（虚拟 ID 或 HA `entity_id`），业务层永不直接使用。
- 能力状态用 `CapabilityValue`（带类型与单位）而非裸 JSON，避免类型错误；落库时序列化为 JSON。
- `Stale`：重启后恢复的旧值，或离线设备的最后值；AI 与 UI 都必须标注，不得当作实时值。

## 2. 能力目录（唯一事实来源）

> **实现状态（F3-01~F3-06）**：能力目录、校验、安全策略、控制中枢、状态存储、验证、幂等、计划、虚拟适配器（53 设备）、设备入库目录、设备 API、WebSocket 状态推送、HA REST/WS 适配器与实体覆盖均已落地；F3-07 真实 HA 联调待令牌。

| 能力 | 值类型 | 范围/取值 | 可写 | 适用设备 | 验证方式 |
| --- | --- | --- | --- | --- | --- |
| `Power` | string | `on/off` | 是 | Light/Outlet/Climate/Cover/MediaPlayer/Hood/BathHeater/Stove | 状态精确匹配 |
| `Brightness` | int | 1–100 | 是 | Light | ±2 |
| `ColorTemperature` | int | 2200–6500 K | 是 | Light | ±100 K |
| `Color` | object | `{h:0-360,s:0-100,v:0-100}` | 是 | Light | 色相 ±5° |
| `TargetTemperature` | double | 16–32 ℃ | 是 | Climate/BathHeater | ±0.5 ℃ |
| `CurrentTemperature` | double | -20–60 ℃ | 否 | Climate/Sensor | 只读 |
| `HvacMode` | string | `off/cool/heat/auto/dry/fan_only` | 是 | Climate | 精确匹配 |
| `FanMode` | string | `auto/low/medium/high` | 是 | Climate/Hood/BathHeater | 精确匹配 |
| `Position` | int | 0–100 | 是 | Cover | ±5 |
| `Volume` | int | 0–100 | 是 | MediaPlayer | ±5 |
| `Playback` | string | `playing/paused/stopped/idle` | 是 | MediaPlayer | 精确匹配 |
| `LockState` | string | `locked/unlocked` | 是 | Lock | 精确匹配 |
| `Presence` | bool | true/false | 否 | Radar | 精确匹配 |
| `Illuminance` | double | 0–200000 lx | 否 | Sensor | 只读 |
| `Temperature` / `Humidity` | double | -20–60 ℃ / 0–100 % | 否 | Sensor | 只读 |
| `DoorState` | string | `open/closed` | 否 | Sensor | 精确匹配 |
| `Alarm` | string | `none/smoke/gas/water` | 否 | Sensor | 精确匹配 |
| `Battery` | int | 0–100 | 否 | Lock/Sensor | 只读 |

规则：

1. 设备类型必须声明其能力子集（`Light` 必须含 `Power`；`Climate` 必须含 `Power/TargetTemperature/HvacMode`）。
2. 参数校验发生在能力目录层，任何适配器不得收到越界值。
3. 单位统一；HA 的 0–255 亮度、0–1 音量在适配器内转换，业务层永不感知。
4. 新增能力必须同时补充：能力目录、虚拟适配器行为、HA 映射、验证谓词、测试。

## 3. 适配器契约

```csharp
public interface IDeviceAdapter
{
    string AdapterKey { get; }
    Task<AdapterHealth> CheckHealthAsync(CancellationToken ct);
    Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(CancellationToken ct);
    Task<DeviceStateSnapshot> GetStateAsync(string externalId, CancellationToken ct);
    Task<AdapterCommandResult> ExecuteAsync(AdapterCommand command, CancellationToken ct);
    IAsyncEnumerable<AdapterEvent> WatchAsync(CancellationToken ct);   // 状态变更流
}

public sealed record AdapterCommand(
    string ExternalId,
    string? ExternalCommandId,
    Capability Capability,
    string Action,
    IReadOnlyDictionary<string, object?> Parameters);
```

约定：

- `DiscoverAsync` 必须幂等：同一 `(HomeId, AdapterKey, ExternalId)` 只产生一个设备。
- `WatchAsync` 只负责推送真实变化（含外部手动操作），不做业务判断。
- 适配器不写数据库、不发领域事件；由 `DeviceStateStore` 统一接收并发布 `DeviceStateChanged`。
- 适配器内部错误统一转换为 `AdapterError(code, message, retryable)`，不得抛原始 `HttpRequestException` 到业务层。
- 任何适配器都必须实现 `CheckHealthAsync`，供仪表盘展示。

## 4. 控制中枢（唯一写入口）

### 4.1 管道

```
IDeviceControlHub.ExecuteAsync(command, context)
 1. 归一化：deviceId/deviceName → DeviceDescriptor；参数默认值补齐
 2. 归属与启用校验（HomeId、Enabled、软删除）
 3. 能力校验（ICapabilityValidator）：能力存在、可写、类型、范围、枚举
 4. 安全校验（ISafetyPolicy）：危险能力、离家场景、夜间限制
 5. 在线校验：Offline → device.offline（不排队、不假装成功）
 6. 幂等：IdempotencyCache.TryGet(key) → 命中直接返回上次结果
 7. 调用适配器：超时、有限重试（见 4.3）
 8. 验证：ICommandVerifier 等待状态达到目标（见 4.4）
 9. 审计：DeviceCommandAudits（成功/失败/未验证/超时/拒绝）
10. 返回 CommandResult(Status, AppliedValues, ObservedValues, Error, DurationMs)
```

### 4.2 结果语义（必须如实传递）

| 状态 | 含义 |
| --- | --- |
| `Succeeded` | 适配器接受且状态验证通过 |
| `Unverified` | 命令已下发，但超时前未观察到期望状态 |
| `Failed` | 适配器明确失败 |
| `Rejected` | 校验/安全策略拒绝，未下发 |
| `Timeout` | 适配器调用超时 |
| `Offline` | 设备离线，未下发 |
| `Cancelled` | 请求被取消 |

### 4.3 超时与重试矩阵

| 操作类型 | 超时 | 自动重试 | 说明 |
| --- | --- | --- | --- |
| 读取状态 | 5s | 2 次（200/600ms） | 幂等 |
| 设置数值（亮度/温度/位置/音量） | 10s | 1 次 | 幂等，重试前重新读状态 |
| 开关/播放/锁定 | 10s | 0 次 | 非幂等，依赖验证与用户重试 |
| 场景/批量计划 | 30s（整单） | 0 次 | 单步按上表；失败不整体回滚 |
| 设备发现 | 30s | 2 次 | 启动与手动刷新 |

429 / 503：遵循 `Retry-After`（上限 10s），最多 2 次；401/403 不重试，标记适配器健康异常。

### 4.4 执行后验证

`ICommandVerifier` 订阅 `IDeviceStateStore` 变化，按能力谓词等待：

| 能力 | 谓词 |
| --- | --- |
| Power | 目标 `on/off` 精确相等 |
| Brightness | `|actual - target| ≤ 2` |
| ColorTemperature | `≤ 100K` |
| TargetTemperature | `≤ 0.5℃` |
| Position | `≤ 5` |
| Volume | `≤ 5` |
| HvacMode / FanMode / Playback / LockState | 精确相等 |

默认等待 3s（可配置）。超时返回 `Unverified` 并附带最后观测值；引擎与 AI 都必须按「未确认」表述。

### 4.5 幂等

- `CommandContext.CommandId` 由调用方提供（AI 工具生成 Guid；场景/自动化使用 `runId:step` 派生）。
- 缓存键：`sha256(homeId|deviceId|capability|action|normalizedParams)`，TTL 5s，内存 LRU（上限 5000）。
- 命中返回 `meta.idempotentHit=true`，不重复写审计（仅在原记录追加命中次数）。

## 5. 执行计划（多设备任务）

```csharp
public sealed record ExecutionPlan(IReadOnlyList<PlanStep> Steps, string? Description);
public sealed record PlanStep(
    int Order, Guid DeviceId, Capability Capability, string Action,
    IReadOnlyDictionary<string, object?> Parameters,
    bool ContinueOnError, string? Condition);
```

执行语义：`Order` 相同的步骤可并行（并发上限 4），不同 `Order` 串行；整体 30s 超时；返回逐步骤结果。

`IPlanValidator` 校验项：

1. 步骤数 1–10，设备不得重复出现同一能力写操作（除非显式允许）。
2. 设备存在、启用、归属当前家庭。
3. 能力存在且可写，参数在范围内。
4. 安全策略：含门锁/灶具时 `RequiresConfirmation`。
5. 条件表达式合法（引用能力必须存在）。
6. 场景循环引用检测（场景 A 调用场景 A/B 再调用 A）。
7. 计划总时长估算 ≤ 上限（含延迟）。
8. 禁止空计划与全只读计划（写入口必须至少一个写操作）。

校验失败返回逐项错误（`stepIndex` + `code` + `message`），不执行任何步骤。

## 6. 虚拟设备适配器

### 6.1 组成

| 组件 | 职责 |
| --- | --- |
| `VirtualDeviceRuntime` | 内存中的虚拟实体集合（按 `ExternalId`），维护能力值 |
| `VirtualDeviceAdapter` | 实现 `IDeviceAdapter`，读写运行时，推送事件 |
| `VirtualWorldSeeder` | 按 `DATABASE_DESIGN.md` §7 创建虚拟世界（幂等） |
| `VirtualFaultInjector` | 离线/超时/拒绝/延迟/状态漂移 |
| `VirtualSensorSimulator` | 手动事件与周期性波动（温湿度漂移、雷达触发） |

行为规则：

- 设置亮度：溢出自动 clamp，并按 `LatencyMs` 延迟生效（默认 80ms）。
- 设置目标温度：立即生效（可选 `DriftRatePerTick` 模拟缓慢变化）。
- 窗帘位置：立即生效；`opening/closing` 过渡状态可配置时长。
- 传感器：只读能力拒绝写命令（`Rejected/not_writable`）。
- 离线：所有命令返回 `Offline`；状态查询返回最后值 + `Online=false`。
- 事件：通过 `Channel<AdapterEvent>` 推送，容量 1000，满时丢弃最旧并计数告警。

### 6.2 故障注入 API（仅开发环境）

```http
POST /api/virtual/faults
{ "deviceId": "...", "kind": "offline|timeout|reject|slow|drift", "durationSeconds": 120, "probability": 1.0 }

POST /api/virtual/sensors/{deviceId}/events
{ "capability": "Presence", "value": true }

POST /api/virtual/world/reset
```

- 注入状态在重启后丢失（不落库）。
- `HomeAI.Api` 通过 `IHostEnvironment.IsDevelopment()` 或 `Adapters:Virtual:Enabled` 双重条件启用。

## 7. Home Assistant 适配器

> **实现状态（当前）**：`IDeviceAdapter` 契约、HA REST 客户端、实体→设备/能力映射、能力→服务调用映射、健康检查、只读实体发现已落地；设备入库、控制中枢、WebSocket 订阅尚未接入。
> 安装完成后的接入步骤见 `HOME_ASSISTANT_SETUP.md`：只改 `Adapters:HomeAssistant:BaseUrl` 与 `HA_TOKEN` 环境变量。
> 当前 `WatchAsync` 使用轮询（`PollIntervalSeconds`），F3-06 替换为 `subscribe_entities`，接口不变。

### 7.1 REST 接口（已核对官方文档）

| 用途 | 请求 |
| --- | --- |
| 连通性 | `GET /api/` → `{"message":"API running."}` |
| 全量状态 | `GET /api/states` |
| 单实体 | `GET /api/states/{entity_id}` |
| 调用服务 | `POST /api/services/{domain}/{service}`，body `{"entity_id": "...", ...}` |
| 鉴权 | `Authorization: Bearer <long-lived token>` |

### 7.2 WebSocket 协议（已核对官方文档）

- 端点：`ws(s)://{host}/api/websocket`。
- 握手：服务端 `{"type":"auth_required","ha_version":...}` → 客户端 `{"type":"auth","access_token":"..."}` → `auth_ok` / `auth_invalid`。
- 命令阶段每个消息带自增 `id`；服务端 `result` 用 `id` 关联，订阅事件为 `{"type":"event","event":{...}}`。
- 订阅：`{"id":N,"type":"subscribe_entities","entity_ids":[...]}`；增量格式 `a`（新增全量）、`c`（变更，含 `+`/`-`）、`r`（移除）。
- 心跳：`{"id":N,"type":"ping"}` → `pong`，30s 间隔。
- 也可用 `call_service` 走 WS；本设计**命令走 REST**（便于超时/重试/审计），WS 只做状态订阅，职责单一。
- 重连：指数退避 1s→30s（±20% 抖动），最多无限重试；连续 10 次失败标记适配器 `Degraded` 并在 UI 告警。重连成功后重新 `subscribe_entities` 并全量对账。

### 7.3 实体 → 设备映射

| HA domain | 设备类型 | 能力映射 |
| --- | --- | --- |
| `light` | Light | `state→Power`；`brightness(0-255)→Brightness`；`color_temp_kelvin→ColorTemperature`；`hs_color/rgb_color→Color` |
| `switch` | Outlet / Light* | `state→Power`；`device_class=outlet` → Outlet；配置覆盖可映射为 Light |
| `climate` | Climate | `state→HvacMode`；`temperature→TargetTemperature`；`current_temperature→CurrentTemperature`；`fan_mode→FanMode` |
| `cover` | Cover | `state=open/closed→Power`；`current_position→Position`；`opening/closing` 为过渡态，不改写 `Power` |
| `media_player` | MediaPlayer/Tv | `state→Playback`；`volume_level(0-1)→Volume` |
| `lock` | Lock | `state→LockState`（`locked/unlocked/jammed`；jammed 映射为异常） |
| `fan` | Hood/BathHeater | `state→Power`；`percentage→FanMode`（区间映射） |
| `sensor` | Sensor | `state→Temperature/Humidity/Illuminance`（按 `device_class`/`unit_of_measurement`） |
| `binary_sensor` | Sensor | `state→Presence/DoorState`（按 `device_class`：motion/occupancy/presence/door/window） |

规则：

- `state == unavailable/unknown` → `Online=false`，保留最后值。
- 同一物理设备多实体（如空调 + 独立温度传感器）默认各自成设备；需要通过 `SystemSettings["ha.entity_overrides"]` 合并时显式配置（`entityId → {deviceType, roomId, hidden, primary}`）。
- 房间映射优先使用 HA 区域（area）名称与本地房间名精确匹配；无法匹配则留空，由用户在设备管理中指派。
- 忽略 `entity_category=diagnostic/config` 的实体，避免设备列表噪声。
- 墙壁开关（`switch`）如果控制的是灯，可配置 `hidden=true` 并从属房间，避免 AI 误把开关当灯操作；见 §8。

### 7.4 服务调用映射

| 能力动作 | HA 服务 | 参数 |
| --- | --- | --- |
| Power on/off（light/switch/fan/media_player/climate） | `{domain}.turn_on/turn_off` | `entity_id` |
| Power on/off（cover） | `cover.open_cover` / `cover.close_cover` | `entity_id` |
| Power on/off（stove/hood/bath heater，按实际实体） | `switch.turn_on/turn_off` 或 `climate.turn_on/turn_off` | `entity_id` |
| Brightness | `light.turn_on` | `brightness_pct`（0–100） |
| ColorTemperature | `light.turn_on` | `color_temp_kelvin` |
| Color | `light.turn_on` | `hs_color: [h, s]` |
| TargetTemperature | `climate.set_temperature` | `temperature` |
| HvacMode | `climate.set_hvac_mode` | `hvac_mode` |
| FanMode | `climate.set_fan_mode` / `fan.set_percentage` | 枚举或百分比 |
| Position | `cover.set_cover_position` | `position` |
| Volume | `media_player.volume_set` | `volume_level` = volume/100 |
| Playback | `media_player.media_play/media_pause/media_stop` | `entity_id` |
| LockState | `lock.lock` / `lock.unlock` | `entity_id` |

错误处理：HA 返回 400（参数/实体无效）→ `adapter.invalid_command`，不重试；401/403 → `adapter.unauthorized`；429/503 → 按 `Retry-After` 重试；超时 → `adapter.timeout`。

## 8. 开关与灯的建模

- **逻辑灯**是 AI/场景的操作对象；**墙壁开关**是控制通道与状态源。
- 虚拟/HA 中 `switch` 实体若被配置为 `hidden=true` 或 `role=wall_switch`，则不进入 AI 工具的设备列表，但保留在设备管理中。
- 双控开关（两个物理开关控制同一灯）：仅同步状态，不产生两个设备；任一开关变化都更新灯的 `Power`。
- 场景与自动化只引用 Light 设备，保证未来更换开关品牌时规则不变。
- 「开关即灯」的灯具（次卫 1、过道 1、洗衣房 1，共 3 个；过道由 2 个开关双控）：不建独立 Light，对应开关设备标注 `AttributesJson.role="light_fixture"`，AI 可按「灯」的语义识别并操作 Power。
- 虚拟家庭设备总数 = 10 个逻辑灯 + 15 个墙壁开关 = 25；墙壁开关默认 `hidden=true`，不进入 AI 设备列表，但保留为状态源与设备管理对象。

## 9. 适配器切换与多适配器共存

- 配置：
  ```jsonc
  "Adapters": {
    "Virtual": { "Enabled": true, "SeedSampleHome": true },
    "HomeAssistant": { "Enabled": false, "BaseUrl": "http://homeassistant.local:8123", "TokenEnvVar": "HA_TOKEN" }
  }
  ```
- 允许同时启用（例如虚拟设备用于回归测试，HA 用于联调）；设备以 `AdapterKey` 区分，同一 `ExternalId` 不跨适配器复用。
- 切到 HA：关闭 Virtual、启用 HomeAssistant → 适配器发现生成/更新设备；场景与自动化引用的 `DeviceId` 通过 `(AdapterKey, ExternalId)` 重新绑定。为减少重绑成本，提供「设备映射迁移」工具（按 ExternalId 匹配），失败时在 UI 明确列出未匹配项。
- 不允许两个适配器声明同一 `(ExternalId)`；启动时检测冲突并拒绝。

## 10. 权威状态与事件

```
适配器 WatchAsync ─┐
REST 命令后回读   ─┼→ DeviceStateStore.Apply(externalId→deviceId, snapshot)
进程启动恢复      ─┘        │
                            ├→ 发布 DeviceStateChanged（含 old/new、source）
                            ├→ 标记持久化脏数据（批量落库）
                            └→ 通知 IRealtimeNotifier（WS 推送）
```

- 同一设备事件按 `UpdatedAt` 排序，旧事件丢弃；但 `Source` 为 `command` 的验证事件优先（避免 HA 延迟事件覆盖）。
- 状态存储为进程内单例，使用 `ConcurrentDictionary<Guid, DeviceStateSnapshot>` + `ImmutableInterlocked` 更新。
- 任何模块读状态必须通过 `IDeviceStateStore`，禁止缓存之外的私有副本。

## 11. 测试要点

| 场景 | 断言 |
| --- | --- |
| 能力越界 | 控制中枢拒绝，适配器调用次数为 0 |
| 离线设备 | 返回 `Offline`，审计记录，无重试 |
| 超时 | 返回 `Timeout`，不产生 `Succeeded` |
| 命令后状态不符 | 返回 `Unverified`，附观测值 |
| 幂等重复命令 | 第二次命中缓存，适配器仅调用一次 |
| 计划含非法步骤 | 整单拒绝，零执行 |
| 虚拟故障注入 | 各类故障产生对应错误码 |
| HA 认证失败 | `adapter.unauthorized`，不重试，健康状态异常 |
| HA WS 断线 | 重连后退避正确，最终状态一致 |
| 多适配器冲突 | 启动失败并给出冲突清单 |
