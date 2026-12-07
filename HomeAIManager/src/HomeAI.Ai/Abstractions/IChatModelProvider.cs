using HomeAI.Ai.Models;

namespace HomeAI.Ai.Abstractions;

/// <summary>
/// 大模型 Provider 统一契约。业务层不得依赖具体供应商或 HTTP 细节。
/// </summary>
public interface IChatModelProvider
{
    string ProviderKey { get; }

    ModelCapabilities Capabilities { get; }

    IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default);
}
