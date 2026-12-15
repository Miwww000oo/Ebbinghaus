using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Tests;

/// <summary>
/// 内存版「数据库上下文」：所有仓储共享同一个实例，
/// SaveChanges 只累计次数，用来验证服务确实提交了改动。
/// </summary>
internal sealed class FakeStore
{
    public List<MemoryItem> Items { get; } = new();
    public List<ReviewState> States { get; } = new();
    public List<ReviewLog> Logs { get; } = new();
    public List<Deck> Decks { get; } = new();

    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>可控时间源，替代 SystemClock。</summary>
internal sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>不落盘的附件存储。</summary>
internal sealed class FakeFileStorage : IFileStorage
{
    public string RootDirectory => "fake-root";

    public Task<string> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        Task.FromResult("attachments/" + Path.GetFileName(sourcePath));

    public Task<string> SaveBytesAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default) =>
        Task.FromResult("attachments/" + fileName);

    public string ResolvePath(string relativePath) => "fake-root/" + relativePath;

    public bool Exists(string relativePath) => true;

    public Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
/// <summary>可控设置：测试里直接改每日新卡上限。</summary>
internal sealed class FakeSettingsService : ISettingsService
{
    public AppSettings Current { get; set; } = AppSettings.Default;

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Current = settings;
        return Task.CompletedTask;
    }
}

/// <summary>卡片仓储：模拟真实仓储的软删过滤、关键字检索与排序。</summary>
internal sealed class FakeMemoryItemRepository(FakeStore store) : IMemoryItemRepository
{
    public Task<IReadOnlyList<MemoryItem>> GetRecentAsync(int count, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MemoryItem> list = store.Items
            .Where(x => !x.IsDeleted)
            .OrderByDescending(x => x.UpdatedAt)
            .Take(count)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<int> CountActiveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(store.Items.Count(x => !x.IsDeleted));

    public Task<MemoryItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.Items.FirstOrDefault(x => x.Id == id));

    public Task<IReadOnlyList<MemoryItem>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var set = ids.ToHashSet();
        IReadOnlyList<MemoryItem> list = store.Items.Where(x => set.Contains(x.Id)).ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<MemoryItem>> SearchAsync(MemoryItemQuery query, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MemoryItem> list = Filter(query).Skip(query.Skip).Take(query.Take).ToList();
        return Task.FromResult(list);
    }

    public Task<int> CountAsync(MemoryItemQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(Filter(query).Count());

    public Task<IReadOnlyList<string>> GetAllTagsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> tags = store.Items
            .Where(x => !x.IsDeleted)
            .SelectMany(x => TagSet.Parse(x.TagsCsv))
            .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Key)
            .ToList();
        return Task.FromResult(tags);
    }

    public void Add(MemoryItem item) => store.Items.Add(item);

    public void Remove(MemoryItem item) => store.Items.Remove(item);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => store.SaveChangesAsync(cancellationToken);
    private IEnumerable<MemoryItem> Filter(MemoryItemQuery query)
    {
        IEnumerable<MemoryItem> source = store.Items.Where(x => !x.IsDeleted);

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim().ToLowerInvariant();
            source = source.Where(x => x.SearchText.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        if (query.DeckId is { } deckId)
            source = source.Where(x => x.DeckId == deckId);

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = query.Tag.Trim();
            source = source.Where(x => TagSet.Parse(x.TagsCsv)
                .Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)));
        }

        if (query.OnlyFavorite)
            source = source.Where(x => x.IsFavorite);

        return query.Sort switch
        {
            MemoryItemSort.CreatedDesc => source.OrderByDescending(x => x.CreatedAt),
            MemoryItemSort.TitleAsc => source.OrderBy(x => x.Title, StringComparer.Ordinal),
            _ => source.OrderByDescending(x => x.UpdatedAt)
        };
    }
}

/// <summary>调度状态仓储。</summary>
internal sealed class FakeReviewStateRepository(FakeStore store) : IReviewStateRepository
{
    public Task<ReviewState?> GetAsync(Guid memoryItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.States.FirstOrDefault(x => x.MemoryItemId == memoryItemId));

    public Task<IReadOnlyList<ReviewState>> GetByItemIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        var set = itemIds.ToHashSet();
        IReadOnlyList<ReviewState> list = store.States.Where(x => set.Contains(x.MemoryItemId)).ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<ReviewState>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReviewState>>(store.States.ToList());

    public Task<IReadOnlyList<ReviewState>> GetDueAsync(DateTimeOffset until, int limit, int maxNew, CancellationToken cancellationToken = default)
    {
        var due = store.States.Where(x => x.NextReviewAt <= until);
        IReadOnlyList<ReviewState> list = due
            .Where(x => x.Status != ReviewCardStatus.New)
            .OrderBy(x => x.NextReviewAt)
            .Take(limit)
            .Concat(due
                .Where(x => x.Status == ReviewCardStatus.New)
                .OrderBy(x => x.NextReviewAt)
                .Take(Math.Max(0, maxNew)))
            .OrderBy(x => x.NextReviewAt)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<int> CountDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.States.Count(x => x.NextReviewAt <= until));

    public Task<int> CountNewDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.States.Count(x => x.Status == ReviewCardStatus.New && x.NextReviewAt <= until));

    public Task<int> CountNewAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(store.States.Count(x => x.Status == ReviewCardStatus.New));

    public void Add(ReviewState state) => store.States.Add(state);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => store.SaveChangesAsync(cancellationToken);
}
/// <summary>复习日志仓储。</summary>
internal sealed class FakeReviewLogRepository(FakeStore store) : IReviewLogRepository
{
    public void Add(ReviewLog log) => store.Logs.Add(log);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => store.SaveChangesAsync(cancellationToken);

    public Task<IReadOnlyList<ReviewLog>> GetSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ReviewLog> list = store.Logs
            .Where(x => x.ReviewedAt >= since)
            .OrderBy(x => x.ReviewedAt)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<ReviewLog>> GetRecentAsync(int count, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ReviewLog> list = store.Logs
            .OrderByDescending(x => x.ReviewedAt)
            .Take(count)
            .ToList();
        return Task.FromResult(list);
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(store.Logs.Count);

    public Task<ReviewLogTotals> GetTotalsAsync(CancellationToken cancellationToken = default)
    {
        if (store.Logs.Count == 0)
            return Task.FromResult(new ReviewLogTotals(0, 0, 0));

        var recalled = store.Logs.Count(x => x.Rating >= 1);
        var average = store.Logs.Average(x => (double)x.ElapsedMilliseconds);
        return Task.FromResult(new ReviewLogTotals(store.Logs.Count, recalled, average));
    }
}

/// <summary>卡组仓储。</summary>
internal sealed class FakeDeckRepository(FakeStore store) : IDeckRepository
{
    public Task<IReadOnlyList<Deck>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Deck>>(store.Decks.ToList());

    public Task<Deck?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.Decks.FirstOrDefault(x => x.Id == id));

    public void Add(Deck deck) => store.Decks.Add(deck);

    public void Remove(Deck deck) => store.Decks.Remove(deck);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => store.SaveChangesAsync(cancellationToken);
}