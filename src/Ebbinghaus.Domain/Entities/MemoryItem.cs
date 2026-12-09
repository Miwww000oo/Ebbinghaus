namespace Ebbinghaus.Domain.Entities;

public enum MemoryItemType
{
    Word,
    Image,
    QuestionAnswer,
    Text,
    Mixed
}

/// <summary>
/// 知识卡片。所有时间字段按约定存 UTC（DateTimeOffset，数据库侧统一写 UTC 偏移）。
/// 软删除 + Version 字段为将来云同步预留。
/// </summary>
public sealed class MemoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? DeckId { get; set; }
    public MemoryItemType ItemType { get; set; } = MemoryItemType.Text;
    public string Title { get; set; } = string.Empty;
    public string ContentJson { get; set; } = "{}";
    public string SearchText { get; set; } = string.Empty;

    /// <summary>逗号分隔的标签串，统一用 ",a,b," 形式便于 Like 查询。</summary>
    public string TagsCsv { get; set; } = string.Empty;

    public bool IsFavorite { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
    public int Version { get; set; } = 1;

    public bool IsDeleted => DeletedAt is not null;

    public void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }

    public void SoftDelete(DateTimeOffset now)
    {
        DeletedAt = now;
        Touch(now);
    }

    public void Restore(DateTimeOffset now)
    {
        DeletedAt = null;
        Touch(now);
    }
}