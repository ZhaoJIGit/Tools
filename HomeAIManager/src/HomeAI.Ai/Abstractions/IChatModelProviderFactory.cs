namespace HomeAI.Ai.Abstractions;

public interface IChatModelProviderFactory
{
    /// <summary>
    /// 依据模型配置创建 Provider；配置缺失、禁用或密钥缺失均抛出可映射的异常。
    /// </summary>
    Task<IChatModelProvider> CreateAsync(
        Guid? modelConfigId,
        CancellationToken cancellationToken = default);
}
