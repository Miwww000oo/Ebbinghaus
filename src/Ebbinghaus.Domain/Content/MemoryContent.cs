namespace Ebbinghaus.Domain.Content;

/// <summary>卡片可编辑内容。图片只存相对路径，文件本体在附件目录。</summary>
public sealed class MemoryContent
{
    public MemoryContentKind Kind { get; set; } = MemoryContentKind.Text;

    /// <summary>正面：单词 / 问题 / 提示。</summary>
    public string Front { get; set; } = string.Empty;

    /// <summary>背面：释义 / 答案 / 正文。</summary>
    public string Back { get; set; } = string.Empty;

    /// <summary>备注、例句、出处等补充说明。</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>主图相对路径（附件目录为根）。</summary>
    public string? ImagePath { get; set; }

    /// <summary>自定义字段，例如音标、词性、多个例句。</summary>
    public List<MemoryField> Fields { get; set; } = new();

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Front) &&
        string.IsNullOrWhiteSpace(Back) &&
        string.IsNullOrWhiteSpace(Notes) &&
        string.IsNullOrWhiteSpace(ImagePath) &&
        Fields.Count == 0;

    /// <summary>用于卡片标题：优先 Front，其次 Back。</summary>
    public string BuildTitle(int maxLength = 60)
    {
        var candidate = !string.IsNullOrWhiteSpace(Front) ? Front : Back;
        candidate = candidate.Replace("\r", " ").Replace("\n", " ").Trim();
        if (candidate.Length == 0)
            return "未命名卡片";
        return candidate.Length <= maxLength ? candidate : candidate[..maxLength] + "…";
    }
}

public sealed record MemoryField(string Label, string Value);