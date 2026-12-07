using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Exceptions;

namespace HomeAI.Api.Endpoints;

public sealed record DeviceCommandRequest(
    string Capability,
    string Action,
    Dictionary<string, object?>? Parameters);

public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/devices");

        group.MapGet("/", GetDevicesAsync);
        group.MapGet("/{deviceId:guid}", GetDeviceAsync);
        group.MapPost("/{deviceId:guid}/commands", ExecuteAsync);

        return app;
    }

    private static async Task<IResult> GetDevicesAsync(
        Guid homeId,
        string? roomId,
        string? deviceType,
        bool? onlineOnly,
        int? limit,
        IDeviceQueryService query,
        CancellationToken cancellationToken)
    {
        Guid? roomFilter = null;

        if (!string.IsNullOrWhiteSpace(roomId))
        {
            if (!Guid.TryParse(roomId, out var room))
            {
                throw new ValidationException("roomId 必须是 GUID");
            }

            roomFilter = room;
        }

        DeviceType? typeFilter = null;

        if (!string.IsNullOrWhiteSpace(deviceType))
        {
            if (!Enum.TryParse<DeviceType>(deviceType, ignoreCase: true, out var type))
            {
                throw new ValidationException(
                    "deviceType 不合法",
                    new Dictionary<string, string> { ["deviceType"] = "未知设备类型" });
            }

            typeFilter = type;
        }

        var devices = await query.ListAsync(
            homeId,
            roomFilter,
            typeFilter,
            onlineOnly ?? false,
            Math.Clamp(limit ?? 50, 1, 50),
            cancellationToken);

        return Results.Ok(new { count = devices.Count, devices });
    }

    private static async Task<IResult> GetDeviceAsync(
        Guid deviceId,
        Guid homeId,
        IDeviceQueryService query,
        CancellationToken cancellationToken)
    {
        var device = await query.FindAsync(homeId, deviceId.ToString(), cancellationToken);

        return device is null
            ? throw new NotFoundException($"设备不存在：{deviceId}")
            : Results.Ok(device);
    }

    private static async Task<IResult> ExecuteAsync(
        Guid deviceId,
        DeviceCommandRequest request,
        IDeviceQueryService query,
        IDeviceControlHub hub,
        CancellationToken cancellationToken)
    {
        _ = query;

        if (!Enum.TryParse<Capability>(request.Capability, ignoreCase: true, out var capability))
        {
            throw new ValidationException(
                "能力不合法",
                new Dictionary<string, string> { ["capability"] = $"未知能力：{request.Capability}" });
        }

        var result = await hub.ExecuteAsync(
            new DeviceCommand(
                deviceId,
                capability,
                request.Action,
                request.Parameters ?? new Dictionary<string, object?>()),
            new CommandContext(ActorType.User, UserConfirmed: true),
            cancellationToken);

        return Results.Ok(result);
    }
}
