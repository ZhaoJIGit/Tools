using System.Globalization;
using System.Text.Json;
using HomeAI.Ai.Models;

namespace HomeAI.Ai.Tools;

/// <summary>
/// 工具参数的显式读取与校验。错误信息面向模型，便于其自我纠正。
/// </summary>
public static class ToolArgumentReader
{
    public static string RequireString(JsonElement arguments, string name, int maxLength = 200)
    {
        var value = OptionalString(arguments, name);

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ToolArgumentException(name, $"缺少必填参数 {name}");
        }

        if (value.Length > maxLength)
        {
            throw new ToolArgumentException(name, $"参数 {name} 长度不能超过 {maxLength}");
        }

        return value;
    }

    public static string? OptionalString(JsonElement arguments, string name)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是字符串");
        }

        return value.GetString();
    }

    public static bool OptionalBool(JsonElement arguments, string name, bool defaultValue = false)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return defaultValue;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ToolArgumentException(name, $"参数 {name} 必须是布尔值")
        };
    }

    public static int OptionalInt(
        JsonElement arguments,
        string name,
        int defaultValue,
        int min,
        int max)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return defaultValue;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是整数");
        }

        if (number < min || number > max)
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须在 {min}–{max} 之间");
        }

        return number;
    }

    public static T RequireEnum<T>(JsonElement arguments, string name)
        where T : struct, Enum
    {
        var text = RequireString(arguments, name);

        if (!Enum.TryParse<T>(text, ignoreCase: true, out var value))
        {
            throw new ToolArgumentException(
                name,
                $"参数 {name} 不支持值 {text}，可选：{string.Join("/", Enum.GetNames<T>())}");
        }

        return value;
    }

    public static IReadOnlyDictionary<string, object?> OptionalObject(
        JsonElement arguments,
        string name)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return new Dictionary<string, object?>();
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是对象");
        }

        return value.EnumerateObject()
            .ToDictionary(
                property => property.Name,
                property => ToObject(property.Value),
                StringComparer.OrdinalIgnoreCase);
    }

    public static JsonElement RequireArray(JsonElement arguments, string name, int minItems, int maxItems)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是数组");
        }

        var count = value.GetArrayLength();
        if (count < minItems || count > maxItems)
        {
            throw new ToolArgumentException(name, $"参数 {name} 元素数量必须在 {minItems}–{maxItems}");
        }

        return value;
    }

    public static Guid? OptionalGuid(JsonElement arguments, string name)
    {
        var text = OptionalString(arguments, name);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!Guid.TryParse(text, out var value))
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是有效 GUID");
        }

        return value;
    }

    public static IReadOnlyList<string>? OptionalStringArray(JsonElement arguments, string name)
    {
        if (!TryGet(arguments, name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new ToolArgumentException(name, $"参数 {name} 必须是字符串数组");
        }

        return value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString()!
                : throw new ToolArgumentException(name, $"参数 {name} 的每个元素必须是字符串"))
            .ToList();
    }

    private static bool TryGet(JsonElement arguments, string name, out JsonElement value)
    {
        if (arguments.ValueKind != JsonValueKind.Object)
        {
            throw new ToolArgumentException("arguments", "工具参数必须是 JSON 对象");
        }

        if (arguments.TryGetProperty(name, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    private static object? ToObject(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        _ => value.Clone()
    };
}
