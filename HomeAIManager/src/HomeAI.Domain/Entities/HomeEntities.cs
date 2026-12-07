using HomeAI.Domain.Enums;

namespace HomeAI.Domain.Entities;

public abstract class EntityBase
{
    public Guid Id { get; set; }
}

public abstract class AuditableEntity : EntityBase
{
    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public abstract class VersionedEntity : AuditableEntity
{
    /// <summary>乐观并发令牌，由 DbContext 在保存时自增。</summary>
    public int Version { get; set; }
}

public sealed class Home : VersionedEntity
{
    public string Name { get; set; } = string.Empty;

    public string TimeZone { get; set; } = "Asia/Shanghai";

    public ICollection<Room> Rooms { get; set; } = new List<Room>();

    public ICollection<Member> Members { get; set; } = new List<Member>();

    public ICollection<Device> Devices { get; set; } = new List<Device>();

    public ICollection<Scene> Scenes { get; set; } = new List<Scene>();

    public ICollection<Automation> Automations { get; set; } = new List<Automation>();

    public ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();

    public ICollection<UserPreference> Preferences { get; set; } = new List<UserPreference>();

    public ICollection<MemoryFact> MemoryFacts { get; set; } = new List<MemoryFact>();

    public ICollection<AuditEvent> AuditEvents { get; set; } = new List<AuditEvent>();
}

public sealed class Room : AuditableEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Floor { get; set; }

    public int SortOrder { get; set; }

    public ICollection<Device> Devices { get; set; } = new List<Device>();
}

public sealed class Member : AuditableEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public MemberRole Role { get; set; } = MemberRole.Member;

    public bool IsActive { get; set; } = true;
}
