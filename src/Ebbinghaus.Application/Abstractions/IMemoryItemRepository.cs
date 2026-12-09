using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

public enum MemoryItemSort
{
    UpdatedDesc = 0,
    CreatedDesc = 1,
    TitleAsc = 2
}

/// <summary>列表查询条件，全部可空表示「不过滤」。</summary>
public sealed record MemoryItemQuery
{
    public string? Keyword { get; init; }
    public Guid? DeckId { get; init; }
    public string? Tag { get; init; }
    public bool OnlyFavorite { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = 50;
    public MemoryItemSort Sort { get; init; } = MemoryItemSort.UpdatedDesc;

    public static MemoryItemQuery All { get; } = new();
}

public interface IMemoryItemRepository
{
    Task<IReadOnlyList<MemoryItem>> GetRecentAsync(int count, CancellationToken cancellationToken = default);
    Task<int> CountActiveAsync(CancellationToken cancellationToken = default);

    Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemoryItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemoryItem>> SearchAsync(MemoryItemQuery query, CancellationToken cancellationToken = default);
    Task<int> CountAsync(MemoryItemQuery query, CancellationToken cancellationToken = default);

    /// <summary>去重后的全部标签（按出现次数降序）。</summary>
    Task<IReadOnlyList<string>> GetAllTagsAsync(CancellationToken cancellationToken = default);

    void Add(MemoryItem item);
    void Remove(MemoryItem item);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}