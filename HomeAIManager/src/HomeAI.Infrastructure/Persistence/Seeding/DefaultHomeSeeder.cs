using HomeAI.Domain.Entities;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.Seeding;

public static class DefaultHomeSeeder
{
    public const string DefaultHomeName = "我的家";

    public static readonly IReadOnlyList<string> RoomNames =
    [
        "主卧",
        "次卧",
        "第三卧室",
        "客厅",
        "餐厅",
        "厨房",
        "主卫",
        "次卫",
        "阳台",
        "洗衣房",
        "过道"
    ];

    private static readonly (string Name, string Description, string Icon)[] BuiltInScenes =
    [
        ("回家模式", "打开玄关与客厅灯光，调节空调与窗帘", "HomeFilled"),
        ("离家模式", "关闭全屋灯光与空调，合上窗帘", "SwitchButton"),
        ("睡眠模式", "关闭主灯，保留夜灯，空调静音", "Moon"),
        ("起床模式", "打开主卧与主卫灯光，拉开窗帘", "Sunrise"),
        ("观影模式", "调暗灯光，关闭窗帘，打开电视", "VideoCamera"),
        ("阅读模式", "提供中性亮度照明", "Reading"),
        ("全屋灯光", "统一控制全屋灯光", "Sunny"),
        ("空调舒适", "按房间占用情况调节空调", "WindPower")
    ];

    public static async Task SeedAsync(HomeAIDbContext db, CancellationToken cancellationToken = default)
    {
        var home = await db.Homes.FirstOrDefaultAsync(x => x.Name == DefaultHomeName, cancellationToken);
        if (home is null)
        {
            home = new Home
            {
                Name = DefaultHomeName,
                TimeZone = "Asia/Shanghai"
            };
            db.Homes.Add(home);
            await db.SaveChangesAsync(cancellationToken);
        }

        var existingRoomNames = await db.Rooms
            .Where(x => x.HomeId == home.Id)
            .Select(x => x.Name)
            .ToListAsync(cancellationToken);

        var missingRooms = RoomNames
            .Where(name => !existingRoomNames.Contains(name, StringComparer.Ordinal))
            .Select((name, index) => new Room
            {
                HomeId = home.Id,
                Name = name,
                SortOrder = RoomNames.ToList().IndexOf(name) + 1
            })
            .ToList();

        if (missingRooms.Count > 0)
        {
            db.Rooms.AddRange(missingRooms);
            await db.SaveChangesAsync(cancellationToken);
        }

        var existingSceneNames = await db.Scenes
            .Where(x => x.HomeId == home.Id)
            .Select(x => x.Name)
            .ToListAsync(cancellationToken);

        var missingScenes = BuiltInScenes
            .Where(scene => !existingSceneNames.Contains(scene.Name, StringComparer.Ordinal))
            .Select(scene => new Scene
            {
                HomeId = home.Id,
                Name = scene.Name,
                Description = scene.Description,
                Icon = scene.Icon,
                IsBuiltIn = true,
                Enabled = true,
                SortOrder = Array.FindIndex(BuiltInScenes, x => x.Name == scene.Name) + 1
            })
            .ToList();

        if (missingScenes.Count > 0)
        {
            db.Scenes.AddRange(missingScenes);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
