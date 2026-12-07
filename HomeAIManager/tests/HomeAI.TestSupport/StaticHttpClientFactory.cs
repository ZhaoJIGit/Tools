namespace HomeAI.TestSupport;

/// <summary>
/// 固定返回同一个 HttpClient 的工厂，便于直接构造使用 IHttpClientFactory 的组件。
/// </summary>
public sealed class StaticHttpClientFactory : IHttpClientFactory
{
    private readonly HttpClient _client;

    public StaticHttpClientFactory(HttpClient client)
    {
        _client = client;
    }

    public HttpClient CreateClient(string name) => _client;
}
