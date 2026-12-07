using HomeAI.Devices.Abstractions;
using HomeAI.Devices.DependencyInjection;
using HomeAI.Devices.Virtual.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace HomeAI.Devices.Virtual.DependencyInjection;

public static class VirtualServiceCollectionExtensions
{
    public static IServiceCollection AddVirtualDeviceAdapter(
        this IServiceCollection services,
        VirtualAdapterOptions options)
    {
        services.AddDeviceCore();
        services.AddSingleton<IOptions<VirtualAdapterOptions>>(Options.Create(options));
        services.TryAddSingleton<VirtualDeviceRuntime>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDeviceAdapter, VirtualDeviceAdapter>());
        return services;
    }
}
