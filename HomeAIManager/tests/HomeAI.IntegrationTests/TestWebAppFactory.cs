using HomeAI.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace HomeAI.IntegrationTests;

/// <summary>
/// 每个测试类独立的宿主与临时目录；不连接 HA、不访问外网。
/// 可通过构造函数传入配置覆盖（如启用某个适配器、调整模型配置）。
/// </summary>
public sealed class TestWebAppFactory : WebApplicationFactory<Program>
{
    private readonly TempDirectory _tempDirectory = new("homeai-it");
    private readonly IReadOnlyDictionary<string, string?> _overrides;

    public TestWebAppFactory()
    {
        _overrides = new Dictionary<string, string?>();
    }

    internal TestWebAppFactory(IReadOnlyDictionary<string, string?> overrides)
    {
        _overrides = overrides;
    }

    public string DatabasePath => _tempDirectory.GetPath("homeai.db");

    public string LogPath => _tempDirectory.GetPath("homeai-.log");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = $"Data Source={DatabasePath}",
                ["Adapters:HomeAssistant:Enabled"] = "false",
                ["Serilog:File:Path"] = LogPath,
                ["Serilog:MinimumLevel"] = "Warning"
            };

            foreach (var (key, value) in _overrides)
            {
                settings[key] = value;
            }

            configuration.AddInMemoryCollection(settings);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        _tempDirectory.Dispose();
    }
}
