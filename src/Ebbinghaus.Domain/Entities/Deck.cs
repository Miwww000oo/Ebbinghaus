namespace Ebbinghaus.Domain.Entities;

/// <summary>卡组/主题，等同于一本书或一个科目。</summary>
public sealed class Deck
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;

    /// <summary>形如 #4456C7 的主题色，用于列表左侧色条。</summary>
    public string ColorHex { get; set; } = "#4456C7";

    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
    public int Version { get; set; } = 1;
}