using Microsoft.Extensions.Options;

namespace HomeAI.Devices.HomeAssistant.Configuration;

public sealed class HomeAssistantOptionsValidator : IValidateOptions<HomeAssistantOptions>
{
    public ValidateOptionsResult Validate(string? name, HomeAssistantOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("Adapters:HomeAssistant:BaseUrl 必须是 http/https 绝对地址");
        }

        if (string.IsNullOrWhiteSpace(options.TokenEnvVar))
        {
            errors.Add("Adapters:HomeAssistant:TokenEnvVar 不能为空");
        }

        if (options.TimeoutSeconds is < 1 or > 120)
        {
            errors.Add("Adapters:HomeAssistant:TimeoutSeconds 必须在 1–120 之间");
        }

        if (options.PollIntervalSeconds is < 1 or > 300)
        {
            errors.Add("Adapters:HomeAssistant:PollIntervalSeconds 必须在 1–300 之间");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
