using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Models;

/// <summary>复习队列里的一张卡（已展开内容，UI 直接渲染）。</summary>
public sealed record ReviewCard
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required MemoryContent Content { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public ReviewCardStatus Status { get; init; }
    public DateTimeOffset DueAt { get; init; }
    public double IntervalDays { get; init; }
    public int LapseCount { get; init; }
    public bool IsNew { get; init; }

    public string Front => Content.Front;
    public string Back => Content.Back;
    public string Notes => Content.Notes;
    public string? ImagePath => Content.ImagePath;
}

/// <summary>提交评分后的回执，UI 用它显示「下次 3 天后」。</summary>
public sealed record ReviewReceipt
{
    public required Guid MemoryItemId { get; init; }
    public required ReviewRating Rating { get; init; }
    public required TimeSpan Interval { get; init; }
    public required DateTimeOffset NextReviewAt { get; init; }
    public string IntervalText { get; init; } = string.Empty;
}