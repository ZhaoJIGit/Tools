using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Control;
using HomeAI.Devices.Safety;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeAI.Devices.DependencyInjection;

public static class DeviceServiceCollectionExtensions
{
    public static IServiceCollection AddDeviceCore(this IServiceCollection services)
    {
        services.TryAddSingleton<IDeviceAdapterRegistry, DeviceAdapterRegistry>();
        services.TryAddSingleton(CapabilityCatalog.Default);
        services.TryAddSingleton<ICapabilityValidator, CapabilityValidator>();
        services.TryAddSingleton<ISafetyPolicy, SafetyPolicy>();
        services.TryAddSingleton<IDeviceStateStore, DeviceStateStore>();
        services.TryAddSingleton<ICommandVerifier, CommandVerifier>();
        services.TryAddSingleton<CommandIdempotencyCache>();

        // IDeviceCatalog / IDeviceControlHub / IPlanValidator / IDeviceQueryService
        // 在 F3-03/F3-04 设备入库后注册，避免在缺少目录实现时通过 DI 解析失败。
        return services;
    }
}
