using HomeAI.Devices.Abstractions;
using HomeAI.Shared.Exceptions;

namespace HomeAI.Api.Endpoints;

public static class AdapterEndpoints
{
    public static IEndpointRouteBuilder MapAdapterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/adapters");

        group.MapGet("/", (IDeviceAdapterRegistry registry) => Results.Ok(
            registry.Adapters.Select(adapter => new { adapterKey = adapter.AdapterKey })));

        group.MapGet("/{adapterKey}/health", GetHealthAsync);
        group.MapGet("/{adapterKey}/devices", GetDevicesAsync);

        return app;
    }

    private static async Task<IResult> GetHealthAsync(
        string adapterKey,
        IDeviceAdapterRegistry registry,
        CancellationToken cancellationToken)
    {
        var adapter = registry.Find(adapterKey)
            ?? throw new NotFoundException($"未找到适配器：{adapterKey}");

        var health = await adapter.CheckHealthAsync(cancellationToken);
        return Results.Ok(health);
    }

    private static async Task<IResult> GetDevicesAsync(
        string adapterKey,
        IDeviceAdapterRegistry registry,
        CancellationToken cancellationToken)
    {
        var adapter = registry.Find(adapterKey)
            ?? throw new NotFoundException($"未找到适配器：{adapterKey}");

        var devices = await adapter.DiscoverAsync(cancellationToken);
        return Results.Ok(new
        {
            adapterKey,
            count = devices.Count,
            devices
        });
    }
}