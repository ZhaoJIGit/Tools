using HomeAI.Domain.Entities;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Infrastructure.Persistence.Seeding;
using HomeAI.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.Persistence;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public async Task Initialize_creates_schema_and_seed_data()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var idGenerator = new SequentialIdGenerator();

        await using (var db = database.CreateContext(clock, idGenerator))
        {
            await DatabaseInitializer.InitializeAsync(db, ct);
        }

        await using (var db = database.CreateContext(clock, idGenerator))
        {
            var home = await db.Homes.SingleAsync(ct);
            Assert.Equal(DefaultHomeSeeder.DefaultHomeName, home.Name);
            Assert.Equal("Asia/Shanghai", home.TimeZone);
            Assert.Equal(DefaultHomeSeeder.RoomNames.Count, await db.Rooms.CountAsync(ct));
            Assert.Equal(8, await db.Scenes.CountAsync(ct));
            Assert.All(await db.Scenes.ToListAsync(ct), scene => Assert.True(scene.IsBuiltIn));
            Assert.Equal(
                DefaultHomeSeeder.RoomNames[0],
                await db.Rooms.OrderBy(x => x.SortOrder).Select(x => x.Name).FirstAsync(ct));
        }
    }

    [Fact]
    public async Task Initialize_is_idempotent()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock();
        var idGenerator = new SequentialIdGenerator();

        for (var i = 0; i < 2; i++)
        {
            await using var db = database.CreateContext(clock, idGenerator);
            await DatabaseInitializer.InitializeAsync(db, ct);
        }

        await using var verification = database.CreateContext(clock, idGenerator);
        Assert.Equal(1, await verification.Homes.CountAsync(ct));
        Assert.Equal(DefaultHomeSeeder.RoomNames.Count, await verification.Rooms.CountAsync(ct));
        Assert.Equal(8, await verification.Scenes.CountAsync(ct));
        Assert.Equal(
            DefaultHomeSeeder.RoomNames.Count,
            await verification.Rooms.Select(x => x.Name).Distinct().CountAsync(ct));
    }

    [Fact]
    public async Task SaveChanges_assigns_ids_timestamps_and_versions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new TempSqliteDatabase();
        var clock = new FakeClock(new DateTimeOffset(2026, 2, 1, 8, 0, 0, TimeSpan.Zero));
        var idGenerator = new SequentialIdGenerator();

        Guid homeId;

        await using (var db = database.CreateContext(clock, idGenerator))
        {
            await db.Database.MigrateAsync(ct);

            var home = new Home { Name = "测试家庭" };
            db.Homes.Add(home);
            await db.SaveChangesAsync(ct);

            homeId = home.Id;
            Assert.NotEqual(Guid.Empty, home.Id);
            Assert.Equal(clock.UtcNow, home.CreatedAt);
            Assert.Equal(clock.UtcNow, home.UpdatedAt);
            Assert.Equal(0, home.Version);
        }

        clock.AdvanceSeconds(60);

        await using (var db = database.CreateContext(clock, idGenerator))
        {
            var home = await db.Homes.SingleAsync(x => x.Id == homeId, ct);
            home.Name = "改名后的家庭";
            await db.SaveChangesAsync(ct);

            Assert.Equal(clock.UtcNow, home.UpdatedAt);
            Assert.Equal(1, home.Version);
            Assert.True(home.CreatedAt < home.UpdatedAt);
        }
    }
}
