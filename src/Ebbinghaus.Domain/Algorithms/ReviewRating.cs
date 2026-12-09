using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Domain.Algorithms;

/// <summary>四档评分。顺序即「记忆强度」递增，持久化时存整型值。</summary>
public enum ReviewRating
{
    Again = 0,
    Hard = 1,
    Good = 2,
    Easy = 3
}

public static class ReviewRatingExtensions
{
    /// <summary>「不算忘记」的评分，用于留存率统计。</summary>
    public static bool IsRecalled(this ReviewRating rating) => rating >= ReviewRating.Hard;

    public static string ToDisplayText(this ReviewRating rating) => rating switch
    {
        ReviewRating.Again => "忘记",
        ReviewRating.Hard => "困难",
        ReviewRating.Good => "记住",
        ReviewRating.Easy => "简单",
        _ => rating.ToString()
    };

    public static ReviewRating FromInt(int value) => value switch
    {
        <= 0 => ReviewRating.Again,
        1 => ReviewRating.Hard,
        2 => ReviewRating.Good,
        _ => ReviewRating.Easy
    };
}

/// <summary>调度器输出：下一次复习时间与新状态。</summary>
public sealed record ReviewResult
{
    public required DateTimeOffset ReviewedAt { get; init; }
    public required DateTimeOffset NextReviewAt { get; init; }
    public required int RepetitionCount { get; init; }
    public required double EaseFactor { get; init; }
    public required TimeSpan Interval { get; init; }
    public ReviewCardStatus Status { get; init; } = ReviewCardStatus.Review;
    public int LapseCount { get; init; }

    public double IntervalDays => Interval.TotalDays;
}

/// <summary>四档评分各自会把卡片推到什么时候，供复习界面按钮下方展示。</summary>
public sealed record ReviewForecast(ReviewRating Rating, TimeSpan Interval, DateTimeOffset NextReviewAt)
{
    public string ToHumanText()
    {
        var minutes = Interval.TotalMinutes;
        if (minutes < 60)
            return $"{Math.Max(1, Math.Round(minutes))} 分钟";

        var hours = Interval.TotalHours;
        if (hours < 24)
            return $"{Math.Round(hours, 1)} 小时";

        var days = Interval.TotalDays;
        if (days < 30)
            return $"{Math.Round(days, 1)} 天";

        if (days < 365)
            return $"{Math.Round(days / 30, 1)} 个月";

        return $"{Math.Round(days / 365, 1)} 年";
    }
}