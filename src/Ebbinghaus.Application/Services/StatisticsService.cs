using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.Application.Services;

/// <summary>统计编排：只负责取数与拼装，纯计算交给 StudyStatisticsCalculator。</summary>
public sealed class StatisticsService(
    IMemoryItemRepository items,
    IReviewService reviews,
    IReviewLogRepository logs,
    IClock clock) : IStatisticsService
{
    /// <summary>连续天数与趋势图只需要近一年的日志；总复习/留存率/平均用时走全量聚合，不受这个窗口限制。</summary>
    private const int HistoryDays = 400;

    public async Task<StudyStatistics> GetSnapshotAsync(int days = 14, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var timeZone = TimeZoneInfo.Local;
        var today = StudyStatisticsCalculator.ToLocalDate(now, timeZone);

        var totalCards = await items.CountActiveAsync(cancellationToken).ConfigureAwait(false);
        var dueToday = await reviews.CountDueAsync(cancellationToken).ConfigureAwait(false);
        var totals = await logs.GetTotalsAsync(cancellationToken).ConfigureAwait(false);
        var logList = await logs.GetSinceAsync(now.AddDays(-HistoryDays), cancellationToken).ConfigureAwait(false);

        var activeDays = logList
            .Select(l => StudyStatisticsCalculator.ToLocalDate(l.ReviewedAt, timeZone))
            .Distinct()
            .ToList();

        var todayReviews = logList.Count(l => StudyStatisticsCalculator.ToLocalDate(l.ReviewedAt, timeZone) == today);

        return new StudyStatistics
        {
            TotalCards = totalCards,
            DueToday = dueToday,
            ReviewedToday = todayReviews,
            TotalReviews = totals.Total,
            CurrentStreak = StudyStatisticsCalculator.CurrentStreak(activeDays, today),
            LongestStreak = StudyStatisticsCalculator.LongestStreak(activeDays),
            RetentionRate = StudyStatisticsCalculator.RetentionRate(totals.Total, totals.Recalled),
            AverageSecondsPerCard = (int)Math.Round(totals.AverageElapsedMilliseconds / 1000d),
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
        var since = StudyStatisticsCalculator.StartOfLocalDayUtc(from, timeZone);
        var logList = await logs.GetSinceAsync(since, cancellationToken).ConfigureAwait(false);

        return StudyStatisticsCalculator.BuildRecent(logList, to, span, timeZone);
    }
}