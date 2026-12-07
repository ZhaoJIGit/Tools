namespace HomeAI.IntegrationTests.Performance;

/// <summary>性能与长稳测试需要稳定资源，禁止与其他测试并行。</summary>
[CollectionDefinition("Performance", DisableParallelization = true)]
public sealed class PerformanceCollection
{
    public const string Name = "Performance";
}
