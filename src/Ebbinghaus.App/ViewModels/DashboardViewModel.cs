using System;
using System.Collections.Generic;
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

    [ObservableProperty]
    private string primaryActionText = "开始今日复习";

    [ObservableProperty]
    private bool canStartReview = true;

    [ObservableProperty]
    private bool showAddFirstCard;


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
            GoalText = $"今日目标 {snapshot.ReviewedToday} / {goal} 次";
            GreetingText = BuildGreeting(snapshot);
            var hasCards = snapshot.TotalCards > 0;
            CanStartReview = snapshot.DueToday > 0;
            ShowAddFirstCard = !hasCards;
            PrimaryActionText = snapshot.DueToday > 0
                ? "开始今日复习"
                : (hasCards ? "今日复习已完成" : "添加第一张知识卡片");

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

    private void BuildTrend(IReadOnlyList<DailyStudyStat> recent)
    {
        if (recent is null || recent.Count == 0)
        {
            // 本来就是空的就不必再 Clear：一次 Reset 也会让折线图把几何重建一遍。
            if (Trend.Count > 0)
                Trend.Clear();

            TrendSummaryText = "最近 7 天还没有复习记录";
            return;
        }

        var total = 0;
        foreach (var stat in recent)
            total += stat.Reviews;

        var bars = new List<DayBar>(recent.Count);
        foreach (var stat in recent)
            bars.Add(DayBar.From(stat));

        TrendSummaryText = total == 0
            ? "最近 7 天还没有复习记录"
            : $"最近 7 天共复习 {total} 次，日均 {(total / 7.0):0.#} 次";

        // 数据没变就不动集合：Clear + 逐条 Add 会让折线图把曲线、面积与 7 组标记整棵重建，
        // 还要把揭示动画连同 7 × 4 条弹出动画重播一遍。
        ContentSync.ReplaceIfChanged(Trend, bars, static (a, b) => a.SameAs(b));
    }

    private async Task LoadRecentAsync()
    {
        var query = new MemoryItemQuery
        {
            // 右栏高度跟着条目数涨，左栏图表固定 180px。实测每行 60px：5 行时右栏底边 ≈914px，
            // 比左栏（≈840px）高 74px，1320×880 默认窗口下整页溢出、右侧出现滚动条（KNOWN-ISSUES 第 6 条）。
            // 3 行时右栏 ≈794px 低于左栏，页面高度回到左栏决定的值；4 行会再高出约 14px，所以 3 是上限。
            Take = 3,
            Sort = MemoryItemSort.CreatedDesc
        };

        var items = await AppServices.MemoryItems.SearchAsync(query);

        var rows = new List<CardRow>(items.Count);
        foreach (var item in items)
            rows.Add(CardRow.From(item));

        // 同上：内容一样就不动集合，最近添加那三行不必重建。
        ContentSync.ReplaceIfChanged(RecentCards, rows, static (a, b) => a.SameAs(b));

        HasRecentCards = RecentCards.Count > 0;
        HasNoRecentCards = !HasRecentCards;
        RecentSummaryText = RecentCards.Count == 0 ? "共 0 张" : $"最近 {RecentCards.Count} 张";
    }
}