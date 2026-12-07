using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace HomeAI.Ai.Providers.OpenAiCompatible;

internal sealed record SseFrame(WireChunk? Chunk, bool IsDone, string? ParseError);

/// <summary>
/// OpenAI 兼容 SSE 解析：只处理 data 行，忽略事件名/注释，以 [DONE] 结束。
/// </summary>
internal static class SseParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static async IAsyncEnumerable<SseFrame> ReadAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            stream,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096,
            leaveOpen: false);

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0 || line.StartsWith(':'))
            {
                continue;
            }

            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();
            if (data.Length == 0)
            {
                continue;
            }

            if (data == "[DONE]")
            {
                yield return new SseFrame(Chunk: null, IsDone: true, ParseError: null);
                yield break;
            }

            WireChunk? chunk = null;
            string? parseError = null;

            try
            {
                chunk = JsonSerializer.Deserialize<WireChunk>(data, JsonOptions);
            }
            catch (JsonException)
            {
                parseError = "模型流返回了无法解析的数据";
            }

            if (parseError is not null)
            {
                yield return new SseFrame(Chunk: null, IsDone: false, ParseError: parseError);
                yield break;
            }

            if (chunk is not null)
            {
                yield return new SseFrame(chunk, IsDone: false, ParseError: null);
            }
        }
    }
}
