using System.Text;
using HomeAI.Ai.Models;

namespace HomeAI.Ai.Agent;

/// <summary>
/// 聚合流式工具调用分片；若 Provider 已给出完整调用则以其为准。
/// </summary>
public sealed class ToolCallCollector
{
    private readonly SortedDictionary<int, Builder> _builders = new();

    public int Count => _builders.Count;

    public void Apply(ChatStreamEvent.ToolCallDelta delta)
    {
        if (!_builders.TryGetValue(delta.Index, out var builder))
        {
            builder = new Builder(delta.Index);
            _builders[delta.Index] = builder;
        }

        builder.Apply(delta);
    }

    public IReadOnlyList<ToolCall> Build()
        => _builders.Values.Select(builder => builder.Build()).ToList();

    public void Reset() => _builders.Clear();

    private sealed class Builder
    {
        private readonly StringBuilder _arguments = new();

        public Builder(int index)
        {
            Index = index;
        }

        public int Index { get; }

        public string? Id { get; private set; }

        public string? Name { get; private set; }

        public void Apply(ChatStreamEvent.ToolCallDelta delta)
        {
            if (!string.IsNullOrWhiteSpace(delta.Id))
            {
                Id = delta.Id;
            }

            if (!string.IsNullOrWhiteSpace(delta.Name))
            {
                Name = delta.Name;
            }

            if (!string.IsNullOrEmpty(delta.ArgumentsFragment))
            {
                _arguments.Append(delta.ArgumentsFragment);
            }
        }

        public ToolCall Build() => new(
            Id ?? $"call_{Index}",
            Name ?? "unknown",
            _arguments.ToString());
    }
}
