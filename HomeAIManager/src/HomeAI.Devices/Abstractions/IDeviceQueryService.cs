using HomeAI.Domain.Enums;
using HomeAI.Devices.Models;

namespace HomeAI.Devices.Abstractions;

public sealed record DeviceSummary(
    Guid Id,
    string Name,
    DeviceType DeviceType,
    Guid? RoomId,
    bool Online,
    IReadOnlyList<Capability> Capabilities,
    IReadOnlyDictionary<Capability, object?> Values,
    string AdapterKey = "",
    string ExternalId = "");

public interface IDeviceQueryService
{
    Task<IReadOnlyList<DeviceSummary>> ListAsync(
        Guid homeId,
        Guid? roomId,
        DeviceType? deviceType,
        bool onlineOnly,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按系统 ID 或名称解析设备；名称支持精确匹配与唯一模糊匹配。
    /// </summary>
    Task<DeviceSummary?> FindAsync(
        Guid homeId,
        string deviceReference,
        CancellationToken cancellationToken = default);
}
