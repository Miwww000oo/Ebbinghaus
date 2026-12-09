using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.Domain.Content;

namespace Ebbinghaus.App.ViewModels.Items;

/// <summary>列表 / 首页共用的一张卡片的显示模型。</summary>
public sealed partial class CardRow : ObservableObject
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string KindText { get; init; } = string.Empty;

    public string Preview { get; init; } = string.Empty;

    public string TagsText { get; init; } = string.Empty;

    public bool HasTags { get; init; }

    public string StatusText { get; init; } = string.Empty;

    public string DueText { get; init; } = string.Empty;

    public string UpdatedText { get; init; } = string.Empty;

    public string IntervalText { get; init; } = string.Empty;

    [ObservableProperty]
    private bool isFavorite;

    public static CardRow From(MemoryItemSummary summary) => new()
    {
        Id = summary.Id,
        Title = string.IsNullOrWhiteSpace(summary.Title) ? "未命名卡片" : summary.Title,
        KindText = summary.KindText,
        Preview = string.IsNullOrWhiteSpace(summary.Preview) ? "（这张卡片还没有更多内容）" : summary.Preview,
        TagsText = TextFormat.FormatTags(summary.Tags),
        HasTags = summary.Tags.Count > 0,
        StatusText = summary.StatusText,
        DueText = summary.DueAt is null ? "尚未安排复习" : $"下次复习 {TextFormat.FormatDue(summary.DueAt)}",
        UpdatedText = TextFormat.ToLocalDateText(summary.UpdatedAt),
        IntervalText = summary.IntervalDays > 0 ? TextFormat.FormatInterval(summary.IntervalDays) : "新卡",
        IsFavorite = summary.IsFavorite
    };
}

/// <summary>趋势柱（高度已按比例算好，XAML 直接绑 Height）。</summary>
public sealed class DayBar
{
    public string Label { get; init; } = string.Empty;

    public double BarHeight { get; init; }

    public string ValueText { get; init; } = string.Empty;

    public string Tooltip { get; init; } = string.Empty;

    public bool HasActivity { get; init; }
}

/// <summary>评分分布条（0~100，用 ProgressBar 呈现）。</summary>
public sealed class RatingBar
{
    public string Label { get; init; } = string.Empty;

    public string CountText { get; init; } = "0 次";

    public string ShareText { get; init; } = "—";

    public double Percent { get; init; }
}

/// <summary>编辑页的类型下拉选项。</summary>
public sealed class KindOption
{
    public KindOption(MemoryContentKind kind, string label, string hint)
    {
        Kind = kind;
        Label = label;
        Hint = hint;
    }

    public MemoryContentKind Kind { get; }

    public string Label { get; }

    public string Hint { get; }
}

/// <summary>月历格子。</summary>
public sealed class CalendarDayCell
{
    public DateOnly Date { get; init; }

    public int DayNumber => Date.Day;

    public bool IsCurrentMonth { get; init; }

    public bool IsToday { get; init; }

    public bool IsSelected { get; set; }

    public int Reviews { get; init; }

    public int NewCards { get; init; }

    public int Lapses { get; init; }

    /// <summary>热力档位 0~4。</summary>
    public int Level { get; init; }

    public string CountText => Reviews == 0 ? string.Empty : Reviews.ToString();
}