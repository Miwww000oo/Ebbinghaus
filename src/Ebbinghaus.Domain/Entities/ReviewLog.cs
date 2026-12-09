namespace Ebbinghaus.Domain.Entities;

/// <summary>每一次评分都写一条日志，统计与日历只依赖它。</summary>
public sealed class ReviewLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MemoryItemId { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }

    /// <summary>评分，对应 Domain.Algorithms.ReviewRating 的整型值。</summary>
    public int Rating { get; set; }

    public double PreviousIntervalDays { get; set; }
    public double NextIntervalDays { get; set; }
    public double EaseFactorAfter { get; set; }

    /// <summary>答题耗时（毫秒），用于统计平均反应时间。</summary>
    public int ElapsedMilliseconds { get; set; }

    public ReviewCardStatus StatusAfter { get; set; }
}