using System.Net.Http.Headers;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.DependencyInjection;
using HomeAI.Devices.HomeAssistant;
using HomeAI.Devices.HomeAssistant.Configuration;
using HomeAI.Devices.HomeAssistant.Mapping;
using HomeAI.Devices.HomeAssistant.Protocol;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace HomeAI.Devices.HomeAssistant.DependencyInjection;

public static class HomeAssistantServiceCollectionExtensions
{
    public static IServiceCollection AddHomeAssistantDeviceAdapter(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDeviceCore();

        services.AddOptions<HomeAssistantOptions>()
            .Bind(configuration.GetSection(HomeAssistantOptions.SectionName))
            .ValidateOnStart();

        services.TryAddSingleton<IValidateOptions<HomeAssistantOptions>, HomeAssistantOptionsValidator>();
        services.TryAddSingleton<IHaTokenProvider, EnvironmentHaTokenProvider>();
        services.TryAddSingleton<HaEntityMapper>();
        services.TryAddSingleton<HaCommandMapper>();
        services.TryAddSingleton<HaRestClient>();
        services.TryAddSingleton<HaWebSocketClient>();

        services.AddHttpClient(HomeAssistantAdapter.HttpClientName, (sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HomeAssistantOptions>>().Value;

            if (Uri.TryCreate($"{options.BaseUrl.TrimEnd('/')}/", UriKind.Absolute, out var baseUri))
            {
                client.BaseAddress = baseUri;
            }

            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 120));
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        });

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IDeviceAdapter, HomeAssistantAdapter>());

        return services;
    }
}
