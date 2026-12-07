using HomeAI.Devices.Models;

namespace HomeAI.Devices.Abstractions;

/// <summary>
/// 设备平台适配器契约。虚拟设备与 Home Assistant 必须实现同一接口；
/// 业务层（场景、自动化、AI 工具）不得直接依赖具体适配器。
/// </summary>
public interface IDeviceAdapter
{
    /// <summary>适配器稳定标识，如 virtual / homeassistant。</summary>
    string AdapterKey { get; }

    Task<AdapterHealth> CheckHealthAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 发现适配器管理的设备。必须幂等：同一 ExternalId 重复发现不得产生重复设备。
    /// </summary>
    Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(CancellationToken cancellationToken);

    Task<AdapterStateSnapshot> GetStateAsync(string externalId, CancellationToken cancellationToken);

    /// <summary>
    /// 执行设备命令。结果必须真实反映适配器接收情况，不得假装成功。
    /// </summary>
    Task<AdapterCommandResult> ExecuteAsync(AdapterCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// 状态变更流。HA 适配器当前以轮询实现，后续升级为 WebSocket 订阅时保持接口不变。
    /// </summary>
    IAsyncEnumerable<AdapterEvent> WatchAsync(CancellationToken cancellationToken);
}
