using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels.Items;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class StatisticsViewModel : ViewModelBase
{
    private const int Days = 14;
    private const double MaxBarHeight = 130;
    private const double MinBarHeight = 4;

    private static readonly string[] RatingLabels = { "忘记", "困难", "记住", "简单" };

    public ObservableCollection<DayBar> Trend { get; } = new();

    public ObservableCollection<RatingBar> RatingBars { get; } = new();

    [ObservableProperty]
    private string totalCardsText = "0";

    [ObservableProperty]
    private string totalReviewsText = "0";

    [ObservableProperty]
    private string retentionText = "—";

    [ObservableProperty]
    private string averageTimeText = "—";

    [ObservableProperty]
    private string currentStreakText = "0 天";

    [ObservableProperty]
    private string longestStreakText = "0 天";

    [ObservableProperty]
    private string rangeText = $"近 {Days} 天还没有复习记录";

    [ObservableProperty]
    private string trendPeakText = "—";

    [ObservableProperty]
    private string sessionTotalText = "本次会话还没有评分记录";

    [ObservableProperty]
    private string ratingHintText = "评分分布按本次会话累计，历史留存率见上方指标。";

    [ObservableProperty]
    private bool hasRatings;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            var snapshot = await AppServices.Statistics.GetSnapshotAsync(Days);

            TotalCardsText = TextFormat.FormatCount(snapshot.TotalCards);
            TotalReviewsText = TextFormat.FormatCount(snapshot.TotalReviews);
            RetentionText = snapshot.TotalReviews == 0 ? "—" : TextFormat.FormatPercent(snapshot.RetentionRate);
            AverageTimeText = snapshot.AverageSecondsPerCard <= 0
                ? "—"
                : TextFormat.FormatDuration(snapshot.AverageSecondsPerCard);
            CurrentStreakText = $"{snapshot.CurrentStreak} 天";
            LongestStreakText = $"{snapshot.LongestStreak} 天";

            BuildTrend(snapshot.Recent);
            BuildRatings();
        }
        catch (Exception ex)
        {
            Report(ex, "加载统计数据失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    private void BuildTrend(IReadOnlyList<DailyStudyStat>? recent)
    {
        Trend.Clear();

        if (recent is null || recent.Count == 0)
        {
            RangeText = $"近 {Days} 天还没有复习记录";
            TrendPeakText = "—";
            return;
        }

        var max = 0;
        var total = 0;
        var lapses = 0;
        DateOnly peakDate = recent[0].Date;

        foreach (var stat in recent)
        {
            total += stat.Reviews;
            lapses += stat.Lapses;
            if (stat.Reviews > max)
            {
                max = stat.Reviews;
                peakDate = stat.Date;
            }
        }

        foreach (var stat in recent)
        {
            var ratio = max <= 0 ? 0 : (double)stat.Reviews / max;
            Trend.Add(new DayBar
            {
                Label = TextFormat.FormatShortDate(stat.Date),
                BarHeight = stat.Reviews <= 0 ? MinBarHeight : Math.Max(MinBarHeight, Math.Round(ratio * MaxBarHeight)),
                ValueText = stat.Reviews.ToString(),
                Tooltip = $"{stat.Date:yyyy-MM-dd} · 复习 {stat.Reviews} 张 · 忘记 {stat.Lapses} 次 · 新卡 {stat.NewCards} 张",
                HasActivity = stat.HasActivity
            });
        }

        RangeText = $"近 {Days} 天共复习 {total} 张 · 忘记 {lapses} 次";
        TrendPeakText = max <= 0 ? "—" : $"峰值 {max} 张（{TextFormat.FormatShortDate(peakDate)}）";
    }

    private void BuildRatings()
    {
        RatingBars.Clear();

        var counts = SessionRatingTally.Snapshot();
        var total = 0;
        var max = 0;

        foreach (var count in counts)
        {
            total += count;
            if (count > max)
                max = count;
        }

        for (var index = 0; index < counts.Length; index++)
        {
            var count = counts[index];
            RatingBars.Add(new RatingBar
            {
                Label = RatingLabels[index],
                CountText = $"{count} 次",
                ShareText = total == 0 ? "—" : $"{count * 100.0 / total:0.#}%",
                Percent = max <= 0 ? 0 : count * 100.0 / max
            });
        }

        HasRatings = total > 0;
        SessionTotalText = total == 0
            ? "本次会话还没有评分记录"
            : $"本次会话共 {total} 次评分";
    }
}