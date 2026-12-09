using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Services;

/// <summary>把标题、正文、备注、标签、自定义字段压成一个可 LIKE 的检索串。</summary>
internal static class SearchTextBuilder
{
    public static string Build(MemoryContent content, IReadOnlyList<string> tags)
    {
        var parts = new List<string>(8)
        {
            content.Front,
            content.Back,
            content.Notes
        };

        foreach (var field in content.Fields)
        {
            parts.Add(field.Label);
            parts.Add(field.Value);
        }

        parts.AddRange(tags);

        var joined = string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return joined.ToLowerInvariant();
    }

    public static string BuildPreview(MemoryContent content, int maxLength = 90)
    {
        var raw = !string.IsNullOrWhiteSpace(content.Back) ? content.Back : content.Notes;
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        raw = raw.Replace("\r", " ").Replace("\n", " ").Trim();
        return raw.Length <= maxLength ? raw : raw[..maxLength] + "…";
    }

    public static MemoryItemType ToItemType(MemoryContentKind kind) => kind switch
    {
        MemoryContentKind.Word => MemoryItemType.Word,
        MemoryContentKind.QuestionAnswer => MemoryItemType.QuestionAnswer,
        MemoryContentKind.Image => MemoryItemType.Image,
        MemoryContentKind.Mixed => MemoryItemType.Mixed,
        _ => MemoryItemType.Text
    };

    public static MemoryContentKind ToContentKind(MemoryItemType type) => type switch
    {
        MemoryItemType.Word => MemoryContentKind.Word,
        MemoryItemType.QuestionAnswer => MemoryContentKind.QuestionAnswer,
        MemoryItemType.Image => MemoryContentKind.Image,
        MemoryItemType.Mixed => MemoryContentKind.Mixed,
        _ => MemoryContentKind.Text
    };
}