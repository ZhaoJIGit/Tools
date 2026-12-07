using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Conversations;
using HomeAI.Ai.Decision;
using HomeAI.Automation.Rules;
using HomeAI.Automation.Scenes;
using HomeAI.Automation.Scheduling;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Control;
using HomeAI.Devices.Query;
using HomeAI.HomeState.Abstractions;
using HomeAI.Infrastructure.Persistence.Conversations;
using HomeAI.Infrastructure.Persistence.Devices;
using HomeAI.Infrastructure.Persistence.HomeAutomation;
using HomeAI.Infrastructure.Persistence.HomeState;
using HomeAI.Infrastructure.Persistence.Ai;
using HomeAI.Infrastructure.Scheduling;
using HomeAI.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HomeAI.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddHomeAiInfrastructure(this IServiceCollection services)
    {
        services.TryAddScoped<IAiModelConfigStore, AiModelConfigStore>();
        services.TryAddSingleton<ISecretResolver, EnvironmentSecretResolver>();
        services.TryAddScoped<IDeviceCommandAuditStore, DeviceCommandAuditStore>();
        services.TryAddScoped<IConversationStore, ConversationStore>();
        services.TryAddScoped<IDeviceCatalog, DeviceCatalog>();
        services.TryAddScoped<IDeviceQueryService, DeviceQueryService>();
        services.TryAddScoped<IPlanValidator, PlanValidator>();
        services.TryAddScoped<IDeviceControlHub, DeviceControlHub>();
        services.TryAddScoped<ISceneService, SceneService>();
        services.TryAddScoped<IAutomationQueryService, AutomationQueryService>();
        services.TryAddSingleton<IHomeStatusProvider, HomeStatusAggregator>();
        services.TryAddSingleton<IEnvironmentService, EnvironmentService>();
        services.TryAddScoped<IUserPreferenceService, UserPreferenceService>();
        services.TryAddScoped<IPreferenceAdminService, UserPreferenceService>();
        services.TryAddScoped<IMemberService, MemberService>();
        services.TryAddScoped<IMemoryService, MemoryService>();
        services.TryAddScoped<IToolInvocationStore, ToolInvocationStore>();
        services.TryAddScoped<IConditionEvaluator, ConditionEvaluator>();
        services.TryAddScoped<IScheduledJobStore, EfScheduledJobStore>();
        services.TryAddSingleton<IScheduler, ScheduledJobScheduler>();
        services.AddSingleton<ConflictArbiter>();
        services.TryAddSingleton<SceneEventHub>();
        services.AddSingleton<AutomationEngine>();
        services.AddSingleton<IAutomationEngine>(sp => sp.GetRequiredService<AutomationEngine>());
        services.AddSingleton<IScheduledJobHandler>(sp => sp.GetRequiredService<AutomationEngine>());
        services.AddHostedService(sp => sp.GetRequiredService<AutomationEngine>());
        services.AddHostedService<ScheduledJobProcessor>();
        return services;
    }
}
