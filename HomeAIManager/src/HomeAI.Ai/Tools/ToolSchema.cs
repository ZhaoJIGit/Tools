using System.Text.Json.Nodes;

namespace HomeAI.Ai.Tools;

/// <summary>
/// 构造 OpenAI/DeepSeek function calling 可接受的 JSON Schema 子集。
/// </summary>
public static class ToolSchema
{
    public static JsonObject Object(
        IReadOnlyDictionary<string, JsonObject> properties,
        params string[] required)
    {
        var propertyNode = new JsonObject();
        foreach (var (name, propertySchema) in properties)
        {
            propertyNode[name] = propertySchema;
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = propertyNode,
            ["additionalProperties"] = false
        };

        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(name => (JsonNode)name).ToArray());
        }

        return schema;
    }

    public static JsonObject EmptyObject() => Object(new Dictionary<string, JsonObject>());

    public static JsonObject String(string description, IEnumerable<string>? allowedValues = null)
    {
        var schema = new JsonObject
        {
            ["type"] = "string",
            ["description"] = description
        };

        if (allowedValues is not null)
        {
            schema["enum"] = new JsonArray(allowedValues.Select(value => (JsonNode)value).ToArray());
        }

        return schema;
    }

    public static JsonObject Integer(string description, int min, int max, int? defaultValue = null)
    {
        var schema = new JsonObject
        {
            ["type"] = "integer",
            ["description"] = description,
            ["minimum"] = min,
            ["maximum"] = max
        };

        if (defaultValue is not null)
        {
            schema["default"] = defaultValue.Value;
        }

        return schema;
    }

    public static JsonObject Boolean(string description, bool? defaultValue = null)
    {
        var schema = new JsonObject
        {
            ["type"] = "boolean",
            ["description"] = description
        };

        if (defaultValue is not null)
        {
            schema["default"] = defaultValue.Value;
        }

        return schema;
    }

    public static JsonObject Array(string description, JsonObject items, int? maxItems = null)
    {
        var schema = new JsonObject
        {
            ["type"] = "array",
            ["description"] = description,
            ["items"] = items
        };

        if (maxItems is not null)
        {
            schema["maxItems"] = maxItems.Value;
        }

        return schema;
    }
}
