namespace HomeAI.IntegrationTests.Scenarios;

/// <summary>家庭场景测试共享真实设备状态，禁止并行执行以避免相互干扰。</summary>
[CollectionDefinition("FamilyScenarios", DisableParallelization = true)]
public sealed class ScenarioCollection
{
    public const string Name = "FamilyScenarios";
}
