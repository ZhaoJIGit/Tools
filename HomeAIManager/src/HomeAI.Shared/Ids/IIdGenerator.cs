namespace HomeAI.Shared.Ids;

public interface IIdGenerator
{
    Guid NewId();
}

/// <summary>
/// 使用 UUIDv7：时间有序，索引友好，适合数据库主键。
/// </summary>
public sealed class GuidIdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}
