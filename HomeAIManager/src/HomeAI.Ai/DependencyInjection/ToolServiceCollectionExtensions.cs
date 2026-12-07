using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Tools;
using HomeAI.Ai.Tools.BuiltIn;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeAI.Ai.DependencyInjection;

public static class ToolServiceCollectionExtensions
{
    public static IServiceCollection AddBuiltInTools(this IServiceCollection services)
    {
        services.TryAddScoped<IToolRegistry, ToolRegistry>();

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetHomeStatusTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetDeviceListTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetDeviceStatusTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, ControlDeviceTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, ControlDevicesTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, ExecuteSceneTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetSceneListTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetAutomationListTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetEnvironmentTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetUserPreferencesTool>());

        return services;
    }

    /// <summary>
    /// 仅注册设备类工具，用于设备目录就绪后先开放设备控制能力。
    /// </summary>
    public static IServiceCollection AddDeviceTools(this IServiceCollection services)
    {
        services.TryAddScoped<IToolRegistry, ToolRegistry>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetDeviceListTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, GetDeviceStatusTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, ControlDeviceTool>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentTool, ControlDevicesTool>());
        return services;
    }
}
