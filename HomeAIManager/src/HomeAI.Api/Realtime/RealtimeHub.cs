using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using HomeAI.Shared.Events;
using HomeAI.Shared.Time;

namespace HomeAI.Api.Realtime;

/// <summary>
/// 极简 WebSocket 广播中心：客户端按主题订阅，只接收订阅事件。
/// </summary>
public sealed class RealtimeHub : IRealtimeNotifier
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConcurrentDictionary<Guid, Client> _clients = new();
    private readonly IClock _clock;

    public RealtimeHub(IClock clock)
    {
        _clock = clock;
    }

    public sealed record Registration(Guid Id, ChannelReader<string> Reader);

    public Registration Register()
    {
        var client = new Client();
        _clients[client.Id] = client;
        return new Registration(client.Id, client.Channel.Reader);
    }

    public void Unregister(Guid clientId)
    {
        if (_clients.TryRemove(clientId, out var client))
        {
            client.Channel.Writer.TryComplete();
        }
    }

    public void Subscribe(Guid clientId, IEnumerable<string> topics)
    {
        if (_clients.TryGetValue(clientId, out var client))
        {
            client.Subscribe(topics);
        }
    }

    public void Send(Guid clientId, object payload)
    {
        if (_clients.TryGetValue(clientId, out var client))
        {
            client.Channel.Writer.TryWrite(JsonSerializer.Serialize(payload, JsonOptions));
        }
    }

    public ValueTask PublishAsync(
        string topic,
        object payload,
        CancellationToken cancellationToken = default)
    {
        var message = JsonSerializer.Serialize(
            new
            {
                type = topic,
                ts = _clock.UtcNow,
                payload
            },
            JsonOptions);

        foreach (var client in _clients.Values)
        {
            if (client.Matches(topic))
            {
                client.Channel.Writer.TryWrite(message);
            }
        }

        return ValueTask.CompletedTask;
    }

    private sealed class Client
    {
        private readonly HashSet<string> _topics = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _gate = new();

        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>慢客户端只保留最近 500 条，避免长时间不读导致内存无限增长。</summary>
        public Channel<string> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<string>(
            new BoundedChannelOptions(500)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

        public void Subscribe(IEnumerable<string> topics)
        {
            lock (_gate)
            {
                foreach (var topic in topics)
                {
                    _topics.Add(topic);
                }
            }
        }

        public bool Matches(string topic)
        {
            lock (_gate)
            {
                return _topics.Count == 0 || _topics.Contains(topic);
            }
        }
    }
}
