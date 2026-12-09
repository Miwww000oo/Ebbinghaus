using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Services;

public sealed class MemoryItemService(
    IMemoryItemRepository items,
    IReviewStateRepository states,
    IFileStorage files,
    IClock clock) : IMemoryItemService
{
    public async Task<IReadOnlyList<MemoryItemSummary>> SearchAsync(MemoryItemQuery query, CancellationToken cancellationToken = default)
    {
        var found = await items.SearchAsync(query, cancellationToken).ConfigureAwait(false);
        if (found.Count == 0)
            return Array.Empty<MemoryItemSummary>();

        var ids = found.Select(x => x.Id).ToList();
        var stateList = await states.GetByItemIdsAsync(ids, cancellationToken).ConfigureAwait(false);
        var stateMap = stateList.ToDictionary(x => x.MemoryItemId);

        var list = new List<MemoryItemSummary>(found.Count);
        foreach (var item in found)
        {
            var content = MemoryContentCodec.Deserialize(item.ContentJson);
            stateMap.TryGetValue(item.Id, out var state);

            list.Add(new MemoryItemSummary
            {
                Id = item.Id,
                Title = item.Title,
                Kind = content.Kind,
                Preview = SearchTextBuilder.BuildPreview(content),
                Tags = TagSet.Parse(item.TagsCsv),
                IsFavorite = item.IsFavorite,
                UpdatedAt = item.UpdatedAt,
                DueAt = state?.NextReviewAt,
                Status = state?.Status ?? ReviewCardStatus.New,
                IntervalDays = state?.IntervalDays ?? 0
            });
        }

        return list;
    }

    public Task<int> CountAsync(MemoryItemQuery query, CancellationToken cancellationToken = default) =>
        items.CountAsync(query, cancellationToken);

    public async Task<MemoryItemDetail?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || item.IsDeleted)
            return null;

        var state = await states.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return ToDetail(item, state);
    }

    public async Task<MemoryItemDetail> CreateAsync(SaveCardRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = clock.UtcNow;
        var content = ToContent(request);
        if (content.IsEmpty)
            throw new InvalidOperationException("卡片内容不能为空：至少填写正面、背面或图片中的一项。");

        var tags = TagSet.Format(request.Tags);
        var item = new MemoryItem
        {
            Id = Guid.NewGuid(),
            DeckId = request.DeckId,
            ItemType = SearchTextBuilder.ToItemType(content.Kind),
            Title = content.BuildTitle(),
            ContentJson = MemoryContentCodec.Serialize(content),
            SearchText = SearchTextBuilder.Build(content, TagSet.Parse(tags)),
            TagsCsv = tags,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1
        };

        items.Add(item);

        // 新卡立刻进入今日队列
        var state = ReviewState.CreateFor(item.Id, now);
        states.Add(state);

        await items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDetail(item, state);
    }

    public async Task<MemoryItemDetail> UpdateAsync(Guid id, SaveCardRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
                   ?? throw new InvalidOperationException("卡片不存在或已被删除。");

        var content = ToContent(request);
        if (content.IsEmpty)
            throw new InvalidOperationException("卡片内容不能为空：至少填写正面、背面或图片中的一项。");

        var tags = TagSet.Format(request.Tags);
        item.DeckId = request.DeckId;
        item.ItemType = SearchTextBuilder.ToItemType(content.Kind);
        item.Title = content.BuildTitle();
        item.ContentJson = MemoryContentCodec.Serialize(content);
        item.TagsCsv = tags;
        item.SearchText = SearchTextBuilder.Build(content, TagSet.Parse(tags));
        item.Touch(clock.UtcNow);

        await items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var state = await states.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return ToDetail(item, state);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || item.IsDeleted)
            return false;

        item.SoftDelete(clock.UtcNow);
        await items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> ToggleFavoriteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || item.IsDeleted)
            return false;

        item.IsFavorite = !item.IsFavorite;
        item.Touch(clock.UtcNow);
        await items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item.IsFavorite;
    }

    public async Task<bool> ResetScheduleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (item is null || item.IsDeleted)
            return false;

        var now = clock.UtcNow;
        var state = await states.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            states.Add(ReviewState.CreateFor(id, now));
        }
        else
        {
            state.LastReviewedAt = null;
            state.NextReviewAt = now;
            state.RepetitionCount = 0;
            state.EaseFactor = 2.5;
            state.IntervalDays = 0;
            state.LapseCount = 0;
            state.TotalReviews = 0;
            state.Status = ReviewCardStatus.New;
        }

        await states.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task<IReadOnlyList<string>> GetTagsAsync(CancellationToken cancellationToken = default) =>
        items.GetAllTagsAsync(cancellationToken);

    public Task<string> ImportImageAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        files.ImportAsync(sourcePath, cancellationToken);

    private static MemoryContent ToContent(SaveCardRequest request) => new()
    {
        Kind = request.Kind,
        Front = request.Front?.Trim() ?? string.Empty,
        Back = request.Back?.Trim() ?? string.Empty,
        Notes = request.Notes?.Trim() ?? string.Empty,
        ImagePath = string.IsNullOrWhiteSpace(request.ImagePath) ? null : request.ImagePath,
        Fields = request.Fields ?? new List<MemoryField>()
    };

    private static MemoryItemDetail ToDetail(MemoryItem item, ReviewState? state)
    {
        var content = MemoryContentCodec.Deserialize(item.ContentJson);
        return new MemoryItemDetail
        {
            Id = item.Id,
            Content = content,
            DeckId = item.DeckId,
            ItemType = item.ItemType,
            Tags = TagSet.Parse(item.TagsCsv),
            IsFavorite = item.IsFavorite,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt,
            Status = state?.Status ?? ReviewCardStatus.New,
            NextReviewAt = state?.NextReviewAt,
            IntervalDays = state?.IntervalDays ?? 0,
            ReviewCount = state?.TotalReviews ?? 0
        };
    }
}