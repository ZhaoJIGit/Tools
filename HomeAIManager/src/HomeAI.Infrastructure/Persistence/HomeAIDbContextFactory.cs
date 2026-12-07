using HomeAI.Shared.Ids;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HomeAI.Infrastructure.Persistence;

/// <summary>
/// dotnet-ef 设计时使用；不读取应用配置，避免迁移命令依赖运行环境。
/// </summary>
public sealed class HomeAIDbContextFactory : IDesignTimeDbContextFactory<HomeAIDbContext>
{
    public HomeAIDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("HOMEAI_DESIGN_CONNECTION")
            ?? "Data Source=:memory:";

        var options = new DbContextOptionsBuilder<HomeAIDbContext>()
            .UseSqlite(connectionString)
            .Options;

        return new HomeAIDbContext(options, new SystemClock(), new GuidIdGenerator());
    }
}
