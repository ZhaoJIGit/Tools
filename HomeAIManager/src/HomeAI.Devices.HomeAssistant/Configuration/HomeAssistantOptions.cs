namespace HomeAI.Devices.HomeAssistant.Configuration;

public sealed class HomeAssistantOptions
{
    public const string SectionName = "Adapters:HomeAssistant";

    /// <summary>关闭时不发起任何外部请求；健康检查返回 NotConfigured。</summary>
    public bool Enabled { get; set; }

    public string BaseUrl { get; set; } = "http://homeassistant.local:8123";

    /// <summary>长期访问令牌所在环境变量名；令牌本身不写入配置文件。</summary>
    public string TokenEnvVar { get; set; } = "HA_TOKEN";

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>WebSocket 不可用时的轮询间隔。</summary>
    public int PollIntervalSeconds { get; set; } = 5;

    /// <summary>优先使用 WebSocket 状态订阅；关闭后回退轮询。</summary>
    public bool UseWebSocket { get; set; } = true;

    /// <summary>
    /// HA 实体覆盖：key 为 entity_id；可指定房间、隐藏与设备类型。
    /// 自动区域映射需要 WS 实体注册表，当前先支持显式覆盖。
    /// </summary>
    public Dictionary<string, HaEntityOverride> EntityOverrides { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}
