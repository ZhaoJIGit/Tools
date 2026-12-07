namespace HomeAI.Domain.Entities;

public sealed class Scene : VersionedEntity
{
    public Guid HomeId { get; set; }

    public Home? Home { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? Icon { get; set; }

    public bool IsBuiltIn { get; set; }

    public bool Enabled { get; set; } = true;

    public int SortOrder { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<SceneAction> Actions { get; set; } = new List<SceneAction>();
}

public sealed class SceneAction : EntityBase
{
    public Guid SceneId { get; set; }

    public Scene? Scene { get; set; }

    public Guid? DeviceId { get; set; }

    public Device? Device { get; set; }

    /// <summary>阶段序号：同组可并行，组间串行。</summary>
    public int StepOrder { get; set; }

    /// <summary>{ capability, action, parameters }</summary>
    public string CommandJson { get; set; } = "{}";

    public int DelayMs { get; set; }

    public bool ContinueOnError { get; set; } = true;

    public string? ConditionJson { get; set; }
}
