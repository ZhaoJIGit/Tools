using HomeAI.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(HomeAIDbContext db, CancellationToken cancellationToken = default)
    {
        await db.Database.MigrateAsync(cancellationToken);

        // WAL 提升并发读性能；busy_timeout 避免瞬时写锁直接失败。
        await ExecutePragmaAsync(db, "PRAGMA journal_mode=WAL;", cancellationToken);
        await ExecutePragmaAsync(db, "PRAGMA busy_timeout=5000;", cancellationToken);
        await ExecutePragmaAsync(db, "PRAGMA foreign_keys=ON;", cancellationToken);

        await DefaultHomeSeeder.SeedAsync(db, cancellationToken);
    }

    private static async Task ExecutePragmaAsync(
        HomeAIDbContext db,
        string pragma,
        CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = pragma;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
