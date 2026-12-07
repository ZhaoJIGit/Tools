using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence.Ai;
using HomeAI.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.Ai;

public sealed class AiModelConfigStoreTests
{
    [Fact]
    public async Task Returns_default_enabled_config_with_mapped_enums()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock();
        var ids = new SequentialIdGenerator();

        await using var db = database.CreateContext(clock, ids);
        await db.Database.MigrateAsync(ct);

        db.AiModelConfigs.AddRange(
            new AiModelConfig
            {
                Name = "disabled",
                ProviderKey = "deepseek",
                BaseUrl = "https://api.deepseek.com",
                Model = "deepseek-flash",
                Enabled = false,
                IsDefault = true
            },
            new AiModelConfig
            {
                Name = "primary",
                ProviderKey = "deepseek",
                BaseUrl = "https://api.deepseek.com",
                Model = "deepseek-flash",
                Enabled = true,
                IsDefault = false,
                Temperature = 0.3,
                MaxTokens = 512,
                ThinkingMode = AiThinkingMode.Enabled,
                ReasoningEffort = "high",
                SupportsTools = true,
                ApiKeyEnvVar = "DEEPSEEK_API_KEY"
            });

        await db.SaveChangesAsync(ct);

        var store = new AiModelConfigStore(db);
        var config = await store.GetAsync(null, ct);

        Assert.NotNull(config);
        Assert.Equal("primary", config.Name);
        Assert.Equal(0.3, config.Temperature);
        Assert.Equal(512, config.MaxTokens);
        Assert.Equal(HomeAI.Ai.Models.ThinkingMode.Enabled, config.ThinkingMode);
        Assert.Equal(HomeAI.Ai.Models.ReasoningEffort.High, config.ReasoningEffort);
        Assert.Equal("DEEPSEEK_API_KEY", config.ApiKeyEnvVar);
    }

    [Fact]
    public async Task Returns_null_when_no_enabled_config_exists()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock();
        var ids = new SequentialIdGenerator();

        await using var db = database.CreateContext(clock, ids);
        await db.Database.MigrateAsync(ct);

        var store = new AiModelConfigStore(db);

        Assert.Null(await store.GetAsync(null, ct));
    }
}
