namespace Ebbinghaus.Domain.Content;

/// <summary>卡片标题、列表预览共用的「压成单行 + 截断」规则，保证两处展示口径一致。</summary>
public static class TextSnippet
{
    /// <summary>换行替换为空格并去掉首尾空白；超过 <paramref name="maxLength"/> 时截断并追加省略号。</summary>
    public static string SingleLine(string text, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(text);

        var line = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return line.Length <= maxLength ? line : line[..maxLength] + "…";
    }
}
