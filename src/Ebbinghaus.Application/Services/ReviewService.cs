using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.Application.Services;

/// <summary>复习编排：取队列、评分、写日志。间隔计算全部委托给 IReviewScheduler。</summary>
public sealed class ReviewService(
    IMemoryItemRepository items,
    IReviewStateRepository states,
    IReviewLogRepository logs,
    IReviewScheduler scheduler,
    IClock clock,
    ISettingsService settings) : IReviewService
{
    /// <summary>队列长度上限。GetQueueAsync 与 CountDueAsync 必须共用同一个值，否则首页数字会和复习页对不上。</summary>
    private const int QueueLimit = 200;

    public async Task<IReadOnlyList<ReviewCard>> GetQueueAsync(int limit = QueueLimit, CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
            return Array.Empty<ReviewCard>();

        var now = clock.UtcNow;
        var newCardBudget = await GetNewCardBudgetAsync(now, cancellationToken).ConfigureAwait(false);
        var dueStates = await states.GetDueAsync(now, limit, newCardBudget, cancellationToken).ConfigureAwait(false);
        if (dueStates.Count == 0)
            return Array.Empty<ReviewCard>();
        var itemIds = dueStates.Select(x => x.MemoryItemId).ToList();
        var itemList = await items.GetByIdsAsync(itemIds, cancellationToken).ConfigureAwait(false);
        var itemMap = itemList.Where(x => !x.IsDeleted).ToDictionary(x => x.Id);

        var queue = new List<ReviewCard>(dueStates.Count);

        foreach (var state in dueStates)
        {
            if (!itemMap.TryGetValue(state.MemoryItemId, out var item))
                continue;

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
                IsNew = state.Status == ReviewCardStatus.New
            });
        }

        return queue;
    }

    /// <summary>今天还能再放多少张新卡：每日上限减去今天已经首次复习过的新卡数。</summary>
    private async Task<int> GetNewCardBudgetAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dailyLimit = (await settings.LoadAsync(cancellationToken).ConfigureAwait(false)).NewCardsPerDay;
        if (dailyLimit <= 0)
            return 0;

        var timeZone = TimeZoneInfo.Local;
        var today = StudyStatisticsCalculator.ToLocalDate(now, timeZone);
        var startOfToday = StudyStatisticsCalculator.StartOfLocalDayUtc(today, timeZone);

        var todayLogs = await logs.GetSinceAsync(startOfToday, cancellationToken).ConfigureAwait(false);
        var introducedToday = todayLogs
            .Where(l => l.PreviousIntervalDays <= 0)
            .Select(l => l.MemoryItemId)
            .Distinct()
            .Count();

        return Math.Max(0, dailyLimit - introducedToday);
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

    /// <summary>今日队列长度，与 GetQueueAsync 同源，首页与复习页因此显示同一个数字。</summary>
    public async Task<int> CountDueAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var budget = await GetNewCardBudgetAsync(now, cancellationToken).ConfigureAwait(false);
        var due = await states.CountDueAsync(now, cancellationToken).ConfigureAwait(false);
        var newDue = await states.CountNewDueAsync(now, cancellationToken).ConfigureAwait(false);

        return Math.Min(QueueLimit, Math.Max(0, due - newDue)) + Math.Min(budget, newDue);
    }

    public Task<int> CountNewAsync(CancellationToken cancellationToken = default) =>
        states.CountNewAsync(cancellationToken);
}