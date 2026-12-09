using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Services;

/// <summary>复习编排：取队列、评分、写日志。间隔计算全部委托给 IReviewScheduler。</summary>
public sealed class ReviewService(
    IMemoryItemRepository items,
    IReviewStateRepository states,
    IReviewLogRepository logs,
    IReviewScheduler scheduler,
    IClock clock) : IReviewService
{
    /// <summary>单轮复习里最多混入多少张新卡，避免一次涌入几百张。</summary>
    private const int MaxNewCardsPerQueue = 20;

    public async Task<IReadOnlyList<ReviewCard>> GetQueueAsync(int limit = 200, CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
            return Array.Empty<ReviewCard>();

        var now = clock.UtcNow;
        var dueStates = await states.GetDueAsync(now, limit, cancellationToken).ConfigureAwait(false);
        if (dueStates.Count == 0)
            return Array.Empty<ReviewCard>();
        var itemIds = dueStates.Select(x => x.MemoryItemId).ToList();
        var itemList = await items.GetByIdsAsync(itemIds, cancellationToken).ConfigureAwait(false);
        var itemMap = itemList.Where(x => !x.IsDeleted).ToDictionary(x => x.Id);

        var queue = new List<ReviewCard>(dueStates.Count);
        var newCount = 0;

        foreach (var state in dueStates)
        {
            if (!itemMap.TryGetValue(state.MemoryItemId, out var item))
                continue;

            var isNew = state.Status == ReviewCardStatus.New;
            if (isNew)
            {
                if (newCount >= MaxNewCardsPerQueue)
                    continue;
                newCount++;
            }

            var content = MemoryContentCodec.Deserialize(item.ContentJson);
            queue.Add(new ReviewCard
            {
                Id = item.Id,
                Title = item.Title,
                Content = content,
                Tags = TagSet.Parse(item.TagsCsv),
                Status = state.Status,
                DueAt = state.NextReviewAt,
                IntervalDays = state.IntervalDays,
                LapseCount = state.LapseCount,
                IsNew = isNew
            });
        }

        return queue;
    }
    public async Task<ReviewReceipt> SubmitAsync(
        Guid memoryItemId,
        ReviewRating rating,
        int elapsedMilliseconds = 0,
        CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var state = await states.GetAsync(memoryItemId, cancellationToken).ConfigureAwait(false);

        if (state is null)
        {
            state = ReviewState.CreateFor(memoryItemId, now);
            states.Add(state);
        }

        var previousInterval = state.IntervalDays;
        var result = scheduler.ScheduleNext(state, rating, now);
        state.Apply(result);

        logs.Add(new ReviewLog
        {
            MemoryItemId = memoryItemId,
            ReviewedAt = now,
            Rating = (int)rating,
            PreviousIntervalDays = previousInterval,
            NextIntervalDays = result.IntervalDays,
            EaseFactorAfter = result.EaseFactor,
            ElapsedMilliseconds = Math.Max(0, elapsedMilliseconds),
            StatusAfter = result.Status
        });

        await states.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await logs.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new ReviewReceipt
        {
            MemoryItemId = memoryItemId,
            Rating = rating,
            Interval = result.Interval,
            NextReviewAt = result.NextReviewAt,
            IntervalText = new ReviewForecast(rating, result.Interval, result.NextReviewAt).ToHumanText()
        };
    }
    public async Task<IReadOnlyList<ReviewForecast>> GetForecastAsync(Guid memoryItemId, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var state = await states.GetAsync(memoryItemId, cancellationToken).ConfigureAwait(false)
                    ?? ReviewState.CreateFor(memoryItemId, now);

        return scheduler.Preview(state, now);
    }

    public Task<int> CountDueAsync(CancellationToken cancellationToken = default) =>
        states.CountDueAsync(clock.UtcNow, cancellationToken);

    public Task<int> CountNewAsync(CancellationToken cancellationToken = default) =>
        states.CountNewAsync(cancellationToken);
}