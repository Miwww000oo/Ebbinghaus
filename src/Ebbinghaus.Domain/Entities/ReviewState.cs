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
    public Guid MemoryItemId { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
    public DateTimeOffset NextReviewAt { get; set; } = DateTimeOffset.UtcNow;
    public int RepetitionCount { get; set; }
    public double EaseFactor { get; set; } = 2.5;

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

    public static ReviewState CreateFor(Guid memoryItemId, DateTimeOffset now) => new()
    {
        MemoryItemId = memoryItemId,
        NextReviewAt = now,
        EaseFactor = 2.5,
        Status = ReviewCardStatus.New
    };
}