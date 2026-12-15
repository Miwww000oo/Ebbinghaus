using Ebbinghaus.Domain.Algorithms;

namespace Ebbinghaus.Domain.Entities;

public enum ReviewCardStatus
{
    New = 0,
    Learning = 1,
    Review = 2,
    Relearning = 3
}

/// <summary>一张卡片的调度状态，与 MemoryItem 一对一。</summary>
public sealed class ReviewState
{
    /// <summary>新卡 / 重置后的初始难度系数，与 ReviewSchedulerOptions.InitialEaseFactor 的默认值一致。</summary>
    public const double DefaultEaseFactor = 2.5;

    public Guid MemoryItemId { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
    public DateTimeOffset NextReviewAt { get; set; } = DateTimeOffset.UtcNow;
    public int RepetitionCount { get; set; }
    public double EaseFactor { get; set; } = DefaultEaseFactor;

    /// <summary>当前间隔（天）。小于 1 的间隔表示学习/重学阶段（分钟级）。</summary>
    public double IntervalDays { get; set; }

    public int LapseCount { get; set; }
    public int TotalReviews { get; set; }
    public ReviewCardStatus Status { get; set; } = ReviewCardStatus.New;

    public bool IsNew => Status == ReviewCardStatus.New && TotalReviews == 0;

    /// <summary>把调度结果写回状态，并累计复习次数。</summary>
    public void Apply(ReviewResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        LastReviewedAt = result.ReviewedAt;
        NextReviewAt = result.NextReviewAt;
        RepetitionCount = result.RepetitionCount;
        EaseFactor = result.EaseFactor;
        IntervalDays = result.IntervalDays;
        LapseCount = result.LapseCount;
        Status = result.Status;
        TotalReviews++;
    }

    /// <summary>把调度进度整体清零，卡片回到「新卡、立即到期」的状态。</summary>
    public void ResetToNew(DateTimeOffset now)
    {
        LastReviewedAt = null;
        NextReviewAt = now;
        RepetitionCount = 0;
        EaseFactor = DefaultEaseFactor;
        IntervalDays = 0;
        LapseCount = 0;
        TotalReviews = 0;
        Status = ReviewCardStatus.New;
    }

    public static ReviewState CreateFor(Guid memoryItemId, DateTimeOffset now) => new()
    {
        MemoryItemId = memoryItemId,
        NextReviewAt = now,
        EaseFactor = DefaultEaseFactor,
        Status = ReviewCardStatus.New
    };
}