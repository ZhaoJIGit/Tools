using HomeAI.Shared.Ids;

namespace HomeAI.TestSupport;

/// <summary>
/// 可预测的 ID 生成器，保证测试可重复。
/// </summary>
public sealed class SequentialIdGenerator : IIdGenerator
{
    private int _counter;

    public Guid NewId()
    {
        _counter++;
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, _counter);
        bytes[15] = 0x01;
        return new Guid(bytes);
    }
}
