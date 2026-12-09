using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Models;

/// <summary>列表行数据。</summary>
public sealed record MemoryItemSummary
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required MemoryContentKind Kind { get; init; }
    public string Preview { get; init; } = string.Empty;
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public bool IsFavorite { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? DueAt { get; init; }
    public ReviewCardStatus Status { get; init; }
    public double IntervalDays { get; init; }

    public string KindText => Kind switch
    {
        MemoryContentKind.Word => "单词",
        MemoryContentKind.QuestionAnswer => "问答",
        MemoryContentKind.Image => "图片",
        MemoryContentKind.Mixed => "混合",
        _ => "文本"
    };

    public string StatusText => Status switch
    {
        ReviewCardStatus.New => "新卡",
        ReviewCardStatus.Learning => "学习中",
        ReviewCardStatus.Relearning => "重学",
        _ => "复习中"
    };
}

/// <summary>编辑页用的完整数据。</summary>
public sealed record MemoryItemDetail
{
    public required Guid Id { get; init; }
    public required MemoryContent Content { get; init; }
    public Guid? DeckId { get; init; }
    public MemoryItemType ItemType { get; init; } = MemoryItemType.Text;
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public bool IsFavorite { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public ReviewCardStatus Status { get; init; }
    public DateTimeOffset? NextReviewAt { get; init; }
    public double IntervalDays { get; init; }
    public int ReviewCount { get; init; }
}

/// <summary>新建 / 保存卡片的入参。</summary>
public sealed record SaveCardRequest
{
    public MemoryContentKind Kind { get; init; } = MemoryContentKind.Text;
    public string Front { get; init; } = string.Empty;
    public string Back { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string? ImagePath { get; init; }
    public List<MemoryField> Fields { get; init; } = new();
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public Guid? DeckId { get; init; }
}