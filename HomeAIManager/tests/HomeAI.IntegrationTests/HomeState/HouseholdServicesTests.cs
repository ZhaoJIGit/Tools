using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence.HomeState;
using HomeAI.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.IntegrationTests.HomeState;

public sealed class HouseholdServicesTests
{
    [Fact]
    public async Task Explicit_preferences_override_household_and_exclude_inferred_from_prompt()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        await using var database = new TempSqliteDatabase();
        var (homeId, memberId) = await SeedAsync(database, clock, ct);

        await using (var db = database.CreateContext(clock))
        {
            var service = new UserPreferenceService(db);

            await service.UpsertAsync(homeId, null, "temperature", "22", PreferenceSource.Inferred, 0.6, ct);
            await service.UpsertAsync(homeId, null, "temperature", "24", PreferenceSource.Explicit, 1.0, ct);
            await service.UpsertAsync(homeId, memberId, "temperature", "26", PreferenceSource.Explicit, 1.0, ct);
            await service.UpsertAsync(homeId, null, "volume", "30", PreferenceSource.Inferred, 0.4, ct);
        }

        await using (var db = database.CreateContext(clock))
        {
            var service = new UserPreferenceService(db);

            var memberPreferences = await service.GetExplicitAsync(homeId, memberId, null, ct);
            var householdPreferences = await service.GetExplicitAsync(homeId, null, null, ct);
            var promptLines = await service.GetPromptLinesAsync(homeId, memberId, ct);

            Assert.Equal("26", Assert.Single(memberPreferences).ValueJson);
            Assert.Equal("24", Assert.Single(householdPreferences).ValueJson);

            var line = Assert.Single(promptLines);
            Assert.Contains("温度偏好：26", line);
            Assert.DoesNotContain("30", line);
        }
    }

    [Fact]
    public async Task Memory_records_keep_confidence_tags_and_source()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        await using var database = new TempSqliteDatabase();
        var (homeId, _) = await SeedAsync(database, clock, ct);

        Guid highId;

        await using (var db = database.CreateContext(clock))
        {
            var service = new MemoryService(db, clock);

            highId = (await service.CreateAsync(
                homeId,
                new HomeAI.HomeState.Abstractions.MemoryInput(
                    null,
                    "用户喜欢暖色灯光",
                    ["灯光", "偏好"],
                    0.9,
                    Guid.NewGuid()),
                ct)).Id;

            await service.CreateAsync(
                homeId,
                new HomeAI.HomeState.Abstractions.MemoryInput(null, "用户偶尔早起", null, 0.4),
                ct);
        }

        await using (var db = database.CreateContext(clock))
        {
            var service = new MemoryService(db, clock);
            var list = await service.ListAsync(homeId, null, null, 10, ct);
            var promptLines = await service.GetPromptLinesAsync(homeId, null, 5, ct);
            var search = await service.ListAsync(homeId, null, "暖色", 10, ct);

            Assert.Equal(2, list.Count);
            Assert.Equal(highId, list[0].Id);
            Assert.Equal(["灯光", "偏好"], list[0].Tags);
            Assert.Equal(0.9, list[0].Confidence);

            var line = promptLines[0];
            Assert.Contains("用户喜欢暖色灯光", line);
            Assert.Contains("置信度 90%", line);
            Assert.Contains("来源：会话记录", line);

            Assert.Single(search);

            Assert.True(await service.DeleteAsync(homeId, highId, ct));
            Assert.False(await service.DeleteAsync(homeId, highId, ct));
        }
    }

    [Fact]
    public async Task Member_lifecycle_lists_and_deactivates()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeClock();
        await using var database = new TempSqliteDatabase();
        await SeedAsync(database, clock, ct);

        await using var db = database.CreateContext(clock);
        var service = new MemberService(db);

        var homeId = await db.Homes.Select(home => home.Id).FirstAsync(ct);
        var created = await service.CreateAsync(homeId, new HomeAI.HomeState.Abstractions.MemberInput("小明", MemberRole.Member), ct);

        Assert.True(created.IsActive);
        Assert.Equal("Member", created.Role);

        var updated = await service.UpdateAsync(
            homeId,
            created.Id,
            new HomeAI.HomeState.Abstractions.MemberInput("小明", MemberRole.Guest, true),
            ct);

        Assert.NotNull(updated);
        Assert.Equal("Guest", updated!.Role);

        Assert.True(await service.DeactivateAsync(homeId, created.Id, ct));
        Assert.DoesNotContain(
            await service.ListAsync(homeId, includeInactive: false, ct),
            member => member.Id == created.Id);
        Assert.Contains(
            await service.ListAsync(homeId, includeInactive: true, ct),
            member => member.Id == created.Id && !member.IsActive);
    }

    private static async Task<(Guid HomeId, Guid MemberId)> SeedAsync(
        TempSqliteDatabase database,
        FakeClock clock,
        CancellationToken cancellationToken)
    {
        await using var db = database.CreateContext(clock);
        await db.Database.MigrateAsync(cancellationToken);

        var home = new Home { Name = "测试家庭" };
        db.Homes.Add(home);
        await db.SaveChangesAsync(cancellationToken);

        var member = new Member
        {
            HomeId = home.Id,
            DisplayName = "主人",
            Role = MemberRole.Owner
        };
        db.Members.Add(member);
        await db.SaveChangesAsync(cancellationToken);

        return (home.Id, member.Id);
    }
}
