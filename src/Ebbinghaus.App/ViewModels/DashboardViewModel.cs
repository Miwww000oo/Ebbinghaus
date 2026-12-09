using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels.Items;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class DashboardViewModel : ViewModelBase
{
    private const double MaxBarHeight = 78;
    private const double MinBarHeight = 4;

    public ObservableCollection<DayBar> Trend { get; } = new();

    public ObservableCollection<CardRow> RecentCards { get; } = new();

    [ObservableProperty]
    private string greetingText = "今天也来巩固一点新知识吧。";

    [ObservableProperty]
    private string dueTodayText = "0";

    [ObservableProperty]
    private string totalCardsText = "0";

    [ObservableProperty]
    private string reviewedTodayText = "0";

    [ObservableProperty]
    private string streakText = "0 天";

    [ObservableProperty]
    private string dueHintText = "今天没有到期卡片";

    [ObservableProperty]
    private string goalText = "今日目标 0 / 0 张";

    [ObservableProperty]
    private double goalValue;

    [ObservableProperty]
    private double goalMaximum = 1;

    [ObservableProperty]
    private string trendSummaryText = "最近 7 天还没有复习记录";

    [ObservableProperty]
    private string recentSummaryText = "共 0 张";

    [ObservableProperty]
    private bool hasRecentCards;

    [ObservableProperty]
    private bool hasNoRecentCards = true;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            var settings = AppServices.CurrentSettings;
            var snapshot = await AppServices.Statistics.GetSnapshotAsync(7);

            DueTodayText = TextFormat.FormatCount(snapshot.DueToday);
            TotalCardsText = TextFormat.FormatCount(snapshot.TotalCards);
            ReviewedTodayText = TextFormat.FormatCount(snapshot.ReviewedToday);
            StreakText = $"{snapshot.CurrentStreak} 天";
            DueHintText = snapshot.DueToday == 0
                ? "今天没有到期卡片，可以添加新知识"
                : $"还有 {snapshot.DueToday} 张等着巩固";

            var goal = Math.Max(1, settings.DailyGoal);
            GoalMaximum = goal;
            GoalValue = Math.Min(snapshot.ReviewedToday, goal);
            GoalText = $"今日目标 {snapshot.ReviewedToday} / {goal} 张";
            GreetingText = BuildGreeting(snapshot);

            BuildTrend(snapshot.Recent);
            await LoadRecentAsync();
        }
        catch (Exception ex)
        {
            Report(ex, "加载首页数据失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    private static string BuildGreeting(StudyStatistics snapshot)
    {
        if (snapshot.TotalCards == 0)
            return "先把第一个知识点收进记忆库吧。";

        if (snapshot.DueToday > 0)
            return $"今天有 {snapshot.DueToday} 张卡片等你复习，先从最重要的开始。";

        if (snapshot.ReviewedToday > 0)
            return "今天的复习已经完成，保持这个节奏。";

        return "今天没有到期卡片，适合整理和添加新知识。";
    }

    private void BuildTrend(System.Collections.Generic.IReadOnlyList<DailyStudyStat> recent)
    {
        Trend.Clear();

        if (recent is null || recent.Count == 0)
        {
            TrendSummaryText = "最近 7 天还没有复习记录";
            return;
        }

        var max = 0;
        var total = 0;
        foreach (var stat in recent)
        {
            total += stat.Reviews;
            if (stat.Reviews > max)
                max = stat.Reviews;
        }

        foreach (var stat in recent)
        {
            var ratio = max <= 0 ? 0 : (double)stat.Reviews / max;
            Trend.Add(new DayBar
            {
                Label = TextFormat.FormatShortDate(stat.Date),
                BarHeight = stat.Reviews <= 0 ? MinBarHeight : Math.Max(MinBarHeight, Math.Round(ratio * MaxBarHeight)),
                ValueText = stat.Reviews.ToString(),
                Tooltip = $"{stat.Date:yyyy-MM-dd} · 复习 {stat.Reviews} 张 · 忘记 {stat.Lapses} 次",
                HasActivity = stat.HasActivity
            });
        }

        TrendSummaryText = total == 0
            ? "最近 7 天还没有复习记录"
            : $"最近 7 天共复习 {total} 张，日均 {(total / 7.0):0.#} 张";
    }

    private async Task LoadRecentAsync()
    {
        var query = new MemoryItemQuery
        {
            Take = 5,
            Sort = MemoryItemSort.CreatedDesc
        };

        var items = await AppServices.MemoryItems.SearchAsync(query);

        RecentCards.Clear();
        foreach (var item in items)
            RecentCards.Add(CardRow.From(item));

        HasRecentCards = RecentCards.Count > 0;
        HasNoRecentCards = !HasRecentCards;
        RecentSummaryText = RecentCards.Count == 0 ? "共 0 张" : $"最近 {RecentCards.Count} 张";
    }
}