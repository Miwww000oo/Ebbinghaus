using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Statistics;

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

    /// <summary>两行显示出来是否完全一样（用于「数据没变就不重排」）。</summary>
    public bool SameAs(CardRow? other) =>
        other is not null
        && Id == other.Id
        && Title == other.Title
        && KindText == other.KindText
        && Preview == other.Preview
        && TagsText == other.TagsText
        && HasTags == other.HasTags
        && StatusText == other.StatusText
        && DueText == other.DueText
        && UpdatedText == other.UpdatedText
        && IntervalText == other.IntervalText
        && IsFavorite == other.IsFavorite;
}

/// <summary>趋势数据点（折线图按 Value 定高度，XAML 不再参与排版）。</summary>
public sealed class DayBar
{
    public string Label { get; init; } = string.Empty;

    public int Value { get; init; }

    public string ValueText { get; init; } = string.Empty;

    public string Tooltip { get; init; } = string.Empty;

    public bool HasActivity { get; init; }

    public static DayBar From(DailyStudyStat stat) => new()
    {
        Label = TextFormat.FormatShortDate(stat.Date),
        Value = stat.Reviews,
        ValueText = stat.Reviews.ToString(),
        Tooltip = $"{stat.Date:yyyy-MM-dd} · 复习 {stat.Reviews} 次 · 涉及 {stat.Cards} 张卡片 · 忘记 {stat.Lapses} 次",
        HasActivity = stat.HasActivity
    };

    /// <summary>两个点画出来是否完全一样（用于「数据没变就不重排」）。</summary>
    public bool SameAs(DayBar? other) =>
        other is not null
        && Label == other.Label
        && Value == other.Value
        && ValueText == other.ValueText
        && Tooltip == other.Tooltip
        && HasActivity == other.HasActivity;
}

/// <summary>评分分布条（0~100，用 ProgressBar 呈现）。</summary>
public sealed class RatingBar
{
    public string Label { get; init; } = string.Empty;

    public string CountText { get; init; } = "0 次";

    public string ShareText { get; init; } = "—";

    public double Percent { get; init; }

    /// <summary>两条显示出来是否完全一样（用于「数据没变就不重排」）。</summary>
    public bool SameAs(RatingBar? other) =>
        other is not null
        && Label == other.Label
        && CountText == other.CountText
        && ShareText == other.ShareText
        && Percent.Equals(other.Percent);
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

    public int Cards { get; init; }

    public int Lapses { get; init; }

    /// <summary>热力档位 0~4。</summary>
    public int Level { get; init; }

    public string CountText => Reviews == 0 ? string.Empty : Reviews.ToString();

    /// <summary>
    /// 两格的**数据**是否一样（不含选中态）。用于「数据没变就不重排」：
    /// 选中态每次进入页面都会按当天重设，不能拿它当「变没变」的依据。
    /// </summary>
    public bool SameDataAs(CalendarDayCell? other) =>
        other is not null
        && Date == other.Date
        && IsCurrentMonth == other.IsCurrentMonth
        && IsToday == other.IsToday
        && Reviews == other.Reviews
        && Cards == other.Cards
        && Lapses == other.Lapses
        && Level == other.Level;
}