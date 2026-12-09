using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ebbinghaus.Domain.Content;

/// <summary>MemoryContent 与 ContentJson 之间的序列化边界，全程序只此一处。</summary>
public static class MemoryContentCodec
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Serialize(MemoryContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return JsonSerializer.Serialize(content, Options);
    }

    public static MemoryContent Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new MemoryContent();

        try
        {
            return JsonSerializer.Deserialize<MemoryContent>(json, Options) ?? new MemoryContent();
        }
        catch (JsonException)
        {
            // 旧数据或手工改坏的 JSON 不应当让整页崩掉
            return new MemoryContent { Kind = MemoryContentKind.Text, Back = json };
        }
    }
}