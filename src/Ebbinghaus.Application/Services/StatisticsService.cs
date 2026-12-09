using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.Application.Services;

/// <summary>统计编排：只负责取数与拼装，纯计算交给 StudyStatisticsCalculator。</summary>
public sealed class StatisticsService(
    IMemoryItemRepository items,
    IReviewStateRepository states,
    IReviewLogRepository logs,
    IClock clock) : IStatisticsService
{
    /// <summary>连续天数需要全量历史，取一年足够覆盖绝大多数使用场景。</summary>
    private const int HistoryDays = 400;

    public async Task<StudyStatistics> GetSnapshotAsync(int days = 14, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var timeZone = TimeZoneInfo.Local;
        var today = StudyStatisticsCalculator.ToLocalDate(now, timeZone);

        var totalCards = await items.CountActiveAsync(cancellationToken).ConfigureAwait(false);
        var dueToday = await states.CountDueAsync(now, cancellationToken).ConfigureAwait(false);
        var logList = await logs.GetSinceAsync(now.AddDays(-HistoryDays), cancellationToken).ConfigureAwait(false);

        var activeDays = logList
            .Select(l => StudyStatisticsCalculator.ToLocalDate(l.ReviewedAt, timeZone))
            .Distinct()
            .ToList();

        var todayReviews = logList.Count(l => StudyStatisticsCalculator.ToLocalDate(l.ReviewedAt, timeZone) == today);
        var todayNew = logList
            .Where(l => StudyStatisticsCalculator.ToLocalDate(l.ReviewedAt, timeZone) == today && l.PreviousIntervalDays <= 0)
            .Select(l => l.MemoryItemId)
            .Distinct()
            .Count();

        var averageSeconds = logList.Count == 0
            ? 0
            : (int)Math.Round(logList.Average(l => (double)Math.Max(0, l.ElapsedMilliseconds)) / 1000d);

        return new StudyStatistics
        {
            TotalCards = totalCards,
            DueToday = dueToday,
            ReviewedToday = todayReviews,
            NewToday = todayNew,
            TotalReviews = logList.Count,
            CurrentStreak = StudyStatisticsCalculator.CurrentStreak(activeDays, today),
            LongestStreak = StudyStatisticsCalculator.LongestStreak(activeDays),
            RetentionRate = StudyStatisticsCalculator.RetentionRate(logList.Select(l => l.Rating)),
            AverageSecondsPerCard = averageSeconds,
            Recent = StudyStatisticsCalculator.BuildRecent(logList, today, Math.Clamp(days, 1, 90), timeZone)
        };
    }
    public async Task<IReadOnlyList<DailyStudyStat>> GetCalendarAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        if (to < from)
            (from, to) = (to, from);

        var span = to.DayNumber - from.DayNumber + 1;
        if (span <= 0)
            return Array.Empty<DailyStudyStat>();

        var timeZone = TimeZoneInfo.Local;
        var since = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), timeZone));
        var logList = await logs.GetSinceAsync(since, cancellationToken).ConfigureAwait(false);

        return StudyStatisticsCalculator.BuildRecent(logList, to, span, timeZone);
    }
}