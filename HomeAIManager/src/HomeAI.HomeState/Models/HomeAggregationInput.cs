using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.HomeState.Abstractions;

public sealed record AggregationRoom(Guid Id, string Name, int SortOrder);

/// <summary>
/// 聚合输入：Room/Device 元数据来自目录，状态只来自 IDeviceStateStore。
/// State 为 null 表示状态未知，而不是离线或默认值。
/// </summary>
public sealed record AggregationDevice(
    Guid Id,
    Guid? RoomId,
    string Name,
    DeviceType DeviceType,
    bool Enabled,
    DeviceState? State);

public sealed record HomeAggregationInput(
    Guid HomeId,
    string? TimeZone,
    DateTimeOffset NowUtc,
    IReadOnlyList<AggregationRoom> Rooms,
    IReadOnlyList<AggregationDevice> Devices);
