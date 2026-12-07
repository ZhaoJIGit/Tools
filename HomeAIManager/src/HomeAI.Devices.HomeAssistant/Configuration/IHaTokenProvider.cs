using Microsoft.Extensions.Options;

namespace HomeAI.Devices.HomeAssistant.Configuration;

public interface IHaTokenProvider
{
    string? GetToken();
}

/// <summary>
/// 只从环境变量读取令牌，避免密钥进入代码库与配置接口。
/// </summary>
public sealed class EnvironmentHaTokenProvider : IHaTokenProvider
{
    private readonly IOptions<HomeAssistantOptions> _options;

    public EnvironmentHaTokenProvider(IOptions<HomeAssistantOptions> options)
    {
        _options = options;
    }

    public string? GetToken()
    {
        var variableName = _options.Value.TokenEnvVar;
        if (string.IsNullOrWhiteSpace(variableName))
        {
            return null;
        }

        var token = Environment.GetEnvironmentVariable(variableName);
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }
}
