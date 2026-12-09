namespace Ebbinghaus.Domain.Statistics;

/// <summary>某一天的学习活动，用于趋势图与日历热力。</summary>
public sealed record DailyStudyStat(DateOnly Date, int Reviews, int Lapses, int NewCards)
{
    public bool HasActivity => Reviews > 0;
}

/// <summary>首页 / 统计页共用的一份快照，避免 UI 到处拼装。</summary>
public sealed record StudyStatistics
{
    public int TotalCards { get; init; }
    public int DueToday { get; init; }
    public int ReviewedToday { get; init; }
    public int NewToday { get; init; }
    public int TotalReviews { get; init; }
    public int CurrentStreak { get; init; }
    public int LongestStreak { get; init; }

    /// <summary>留存率（困难及以上评分的占比），0~1。</summary>
    public double RetentionRate { get; init; }

    public int AverageSecondsPerCard { get; init; }
    public IReadOnlyList<DailyStudyStat> Recent { get; init; } = Array.Empty<DailyStudyStat>();

    public static StudyStatistics Empty { get; } = new();
}