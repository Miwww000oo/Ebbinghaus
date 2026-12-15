using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Domain.Statistics;

/// <summary>纯计算：只吃日志和时区，不碰数据库，方便单测与复用。</summary>
public static class StudyStatisticsCalculator
{
    public static DateOnly ToLocalDate(DateTimeOffset value, TimeZoneInfo timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, timeZone).DateTime);

    /// <summary>某个本地日期的 00:00（按 <paramref name="timeZone"/>）对应的 UTC 时刻，用作「从哪天开始取日志」的边界。</summary>
    public static DateTimeOffset StartOfLocalDayUtc(DateOnly date, TimeZoneInfo timeZone) =>
        new(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone));

    /// <summary>当前连续天数：今天没学但昨天学了，仍算连续（今天还没开始刷）。</summary>
    public static int CurrentStreak(IEnumerable<DateOnly> activeDays, DateOnly today)
    {
        var set = activeDays.ToHashSet();
        if (set.Count == 0)
            return 0;

        var cursor = set.Contains(today) ? today : today.AddDays(-1);
        var streak = 0;
        while (set.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }

        return streak;
    }

    public static int LongestStreak(IEnumerable<DateOnly> activeDays)
    {
        var ordered = activeDays.Distinct().OrderBy(d => d).ToList();
        if (ordered.Count == 0)
            return 0;

        var longest = 1;
        var current = 1;
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i] == ordered[i - 1].AddDays(1))
                current++;
            else
                current = 1;

            if (current > longest)
                longest = current;
        }

        return longest;
    }

    /// <summary>留存率 = 「困难/记住/简单」次数 ÷ 总复习次数。</summary>
    public static double RetentionRate(int totalReviews, int recalledReviews) =>
        totalReviews <= 0 ? 0 : (double)recalledReviews / totalReviews;

    public static IReadOnlyList<DailyStudyStat> BuildRecent(
        IEnumerable<ReviewLog> logs,
        DateOnly today,
        int days,
        TimeZoneInfo timeZone)
    {
        if (days <= 0)
            return Array.Empty<DailyStudyStat>();

        var start = today.AddDays(-(days - 1));
        var buckets = new Dictionary<DateOnly, (int Reviews, int Lapses, HashSet<Guid> Items)>();

        foreach (var log in logs)
        {
            var date = ToLocalDate(log.ReviewedAt, timeZone);
            if (date < start || date > today)
                continue;

            buckets.TryGetValue(date, out var bucket);
            if (bucket.Items is null)
                bucket = (0, 0, new HashSet<Guid>());

            bucket.Reviews++;
            if (log.Rating <= 0)
                bucket.Lapses++;
            bucket.Items!.Add(log.MemoryItemId);
            buckets[date] = bucket;
        }

        var result = new List<DailyStudyStat>(days);
        for (var i = 0; i < days; i++)
        {
            var date = start.AddDays(i);
            if (buckets.TryGetValue(date, out var bucket))
                result.Add(new DailyStudyStat(date, bucket.Reviews, bucket.Lapses, bucket.Items!.Count));
            else
                result.Add(new DailyStudyStat(date, 0, 0, 0));
        }

        return result;
    }
}