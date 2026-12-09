using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Repositories;

/// <summary>
/// 卡片仓储。所有查询一律过滤软删除；标签以 ",a,b," 形态落库，用 LIKE ",tag," 精确命中。
/// 列表查询走 AsNoTracking，按 Id 取单个实体保持跟踪，方便服务层改完直接 SaveChanges。
/// </summary>
public sealed class MemoryItemRepository(EbbinghausDbContext db) : IMemoryItemRepository
{
    public async Task<IReadOnlyList<MemoryItem>> GetRecentAsync(int count, CancellationToken cancellationToken = default)
    {
        if (count <= 0)
            return Array.Empty<MemoryItem>();

        return await ActiveItems()
            .OrderByDescending(x => x.UpdatedAt)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveAsync(CancellationToken cancellationToken = default) =>
        ActiveItems().CountAsync(cancellationToken);

    public Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        TrackedActive().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<MemoryItem>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
            return Array.Empty<MemoryItem>();

        return await TrackedActive()
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MemoryItem>> SearchAsync(
        MemoryItemQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var items = ApplyFilter(ActiveItems(), query);

        items = query.Sort switch
        {
            MemoryItemSort.CreatedDesc => items.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id),
            MemoryItemSort.TitleAsc => items.OrderBy(x => x.Title).ThenBy(x => x.Id),
            _ => items.OrderByDescending(x => x.UpdatedAt).ThenBy(x => x.Id)
        };

        var skip = Math.Max(0, query.Skip);
        var take = query.Take <= 0 ? 50 : query.Take;

        return await items.Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(MemoryItemQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ApplyFilter(ActiveItems(), query).CountAsync(cancellationToken);
    }

    /// <summary>读出全部 TagsCsv，在内存里拆分去重，按出现次数降序（同次数按名称升序）。</summary>
    public async Task<IReadOnlyList<string>> GetAllTagsAsync(CancellationToken cancellationToken = default)
    {
        var csvs = await ActiveItems()
            .Select(x => x.TagsCsv)
            .ToListAsync(cancellationToken);

        var counter = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var csv in csvs)
        {
            foreach (var tag in TagSet.Parse(csv))
                counter[tag] = counter.GetValueOrDefault(tag) + 1;
        }

        return counter
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Key)
            .ToList();
    }

    public void Add(MemoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        db.MemoryItems.Add(item);
    }

    public void Remove(MemoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        db.MemoryItems.Remove(item);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);

    private IQueryable<MemoryItem> ActiveItems() =>
        db.MemoryItems.AsNoTracking().Where(x => x.DeletedAt == null);

    private IQueryable<MemoryItem> TrackedActive() =>
        db.MemoryItems.Where(x => x.DeletedAt == null);

    private static IQueryable<MemoryItem> ApplyFilter(IQueryable<MemoryItem> items, MemoryItemQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            // SQLite 的 LIKE 对 ASCII 默认不区分大小写
            var pattern = $"%{EscapeLike(query.Keyword.Trim())}%";
            items = items.Where(x => EF.Functions.Like(x.SearchText, pattern, "\\"));
        }

        if (query.DeckId is { } deckId)
            items = items.Where(x => x.DeckId == deckId);

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = query.Tag.Trim().Trim(',');
            if (tag.Length > 0)
            {
                var pattern = $"%,{EscapeLike(tag)},%";
                items = items.Where(x => EF.Functions.Like(x.TagsCsv, pattern, "\\"));
            }
        }

        if (query.OnlyFavorite)
            items = items.Where(x => x.IsFavorite);

        return items;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}