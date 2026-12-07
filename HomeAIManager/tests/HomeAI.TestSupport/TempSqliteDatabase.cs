using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Ids;
using HomeAI.Shared.Time;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.TestSupport;

/// <summary>
/// 每个测试独立的 SQLite 文件库；测试结束时清理主文件与 WAL/SHM。
/// </summary>
public sealed class TempSqliteDatabase : IAsyncDisposable
{
    public TempSqliteDatabase()
    {
        DatabasePath = Path.Combine(
            Path.GetTempPath(),
            $"homeai-tests-{Guid.NewGuid():N}.db");
    }

    public string DatabasePath { get; }

    public string ConnectionString => $"Data Source={DatabasePath}";

    public HomeAIDbContext CreateContext(IClock? clock = null, IIdGenerator? idGenerator = null)
    {
        var options = new DbContextOptionsBuilder<HomeAIDbContext>()
            .UseSqlite(ConnectionString)
            .Options;

        return new HomeAIDbContext(
            options,
            clock ?? new SystemClock(),
            idGenerator ?? new GuidIdGenerator());
    }

    public async ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        await Task.Yield();

        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = DatabasePath + suffix;
            if (File.Exists(file))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // 测试清理失败不掩盖测试结果；临时文件由系统回收。
                }
            }
        }
    }
}
