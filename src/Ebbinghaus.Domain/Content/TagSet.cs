namespace Ebbinghaus.Domain.Content;

/// <summary>标签以 ",a,b," 形式落库，便于 SQL LIKE '%\,a,%' 精确匹配。</summary>
public static class TagSet
{
    private const char Separator = ',';

    public static IReadOnlyList<string> Parse(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            return Array.Empty<string>();

        return csv.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string Format(IEnumerable<string>? tags)
    {
        if (tags is null)
            return string.Empty;

        var cleaned = tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().Replace(Separator.ToString(), string.Empty))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return cleaned.Count == 0 ? string.Empty : "," + string.Join(Separator, cleaned) + Separator;
    }

    /// <summary>把用户输入 "英语, 四级  单词" 直接转成存储形态。</summary>
    public static string FromUserInput(string? input) =>
        Format(Parse(input?.Replace('，', Separator).Replace(' ', Separator)));
}