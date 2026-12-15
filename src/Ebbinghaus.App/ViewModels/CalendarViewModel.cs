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

public sealed partial class CalendarViewModel : ViewModelBase
{
    private DateOnly _monthAnchor;

    /// <summary>格子数据重建完成（页面据此重新绘制 42 格网格）。</summary>
    public event EventHandler? LayoutChanged;

    public ObservableCollection<CalendarDayCell> Days { get; } = new();

    [ObservableProperty]
    private string monthText = string.Empty;

    [ObservableProperty]
    private string summaryText = string.Empty;

    [ObservableProperty]
    private string selectedTitleText = "选择某一天查看详情";

    [ObservableProperty]
    private string selectedDetailText = "热力越深，说明那天复习得越多。";

    [ObservableProperty]
    private string legendText = "按当天复习次数着色";

    [RelayCommand]
    private async Task LoadAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        _monthAnchor = new DateOnly(today.Year, today.Month, 1);
        await BuildAsync(today);
    }

    [RelayCommand]
    private async Task PreviousMonthAsync()
    {
        _monthAnchor = _monthAnchor.AddMonths(-1);
        await BuildAsync(GetDefaultSelection());
    }

    [RelayCommand]
    private async Task NextMonthAsync()
    {
        _monthAnchor = _monthAnchor.AddMonths(1);
        await BuildAsync(GetDefaultSelection());
    }

    [RelayCommand]
    private async Task GoTodayAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        _monthAnchor = new DateOnly(today.Year, today.Month, 1);
        await BuildAsync(today);
    }

    public async Task SelectDayAsync(CalendarDayCell? cell)
    {
        if (cell is null)
            return;

        foreach (var day in Days)
            day.IsSelected = ReferenceEquals(day, cell);

        UpdateSelectedText(cell);
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        await Task.CompletedTask;
    }

    private DateOnly GetDefaultSelection()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return today.Year == _monthAnchor.Year && today.Month == _monthAnchor.Month
            ? today
            : _monthAnchor;
    }

    private async Task BuildAsync(DateOnly selectedDate)
    {
        ClearError();
        MonthText = TextFormat.FormatMonth(_monthAnchor);

        var offset = ((int)_monthAnchor.DayOfWeek + 6) % 7;
        var start = _monthAnchor.AddDays(-offset);
        var today = DateOnly.FromDateTime(DateTime.Today);

        var stats = new Dictionary<DateOnly, DailyStudyStat>();

        try
        {
            // 查整个 42 格窗口，网格首尾那几格是上/下月的日期，也要显示真实数据
            var dailyStats = await AppServices.Statistics.GetCalendarAsync(start, start.AddDays(41));
            foreach (var stat in dailyStats)
                stats[stat.Date] = stat;
        }
        catch (Exception ex)
        {
            Report(ex, "加载学习日历失败：");
        }

        var monthMax = 0;
        var monthTotal = 0;
        var activeDays = 0;

        foreach (var pair in stats)
        {
            if (pair.Key.Month != _monthAnchor.Month || pair.Key.Year != _monthAnchor.Year)
                continue;

            monthTotal += pair.Value.Reviews;
            if (pair.Value.Reviews > 0)
                activeDays++;
            if (pair.Value.Reviews > monthMax)
                monthMax = pair.Value.Reviews;
        }

        var cells = new List<CalendarDayCell>(42);
        for (var index = 0; index < 42; index++)
        {
            var date = start.AddDays(index);
            stats.TryGetValue(date, out var stat);

            var reviews = stat?.Reviews ?? 0;
            cells.Add(new CalendarDayCell
            {
                Date = date,
                IsCurrentMonth = date.Month == _monthAnchor.Month && date.Year == _monthAnchor.Year,
                IsToday = date == today,
                Reviews = reviews,
                Cards = stat?.Cards ?? 0,
                Lapses = stat?.Lapses ?? 0,
                Level = CalculateLevel(reviews, monthMax)
            });
        }

        // 数据没变就保留原来的格子实例：页面里每个格子的 Border.Tag 指着这些实例，
        // 换一批新实例会让点选落到已经不在 Days 里的旧对象上（选中态直接丢了）。
        ContentSync.ReplaceIfChanged(Days, cells, static (a, b) => a.SameDataAs(b));

        // 选中态每次进入都按 selectedDate 重设（LoadAsync 选今天），不能拿它当「变没变」的依据，
        // 所以这里对保留下来的实例显式重置一遍。
        CalendarDayCell? selectedCell = null;
        foreach (var day in Days)
        {
            day.IsSelected = day.Date == selectedDate;

            if (day.IsSelected)
                selectedCell = day;
        }

        selectedCell ??= Days.Count > 0 ? Days[0] : null;
        if (selectedCell is not null)
        {
            selectedCell.IsSelected = true;
            UpdateSelectedText(selectedCell);
        }

        SummaryText = monthTotal == 0
            ? "本月还没有复习记录"
            : $"本月复习 {monthTotal} 次 · 活跃 {activeDays} 天 · 单日峰值 {monthMax} 次";

        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private static int CalculateLevel(int reviews, int monthMax)
    {
        if (reviews <= 0)
            return 0;

        if (monthMax <= 1)
            return 4;

        var ratio = (double)reviews / monthMax;
        if (ratio <= 0.25)
            return 1;
        if (ratio <= 0.5)
            return 2;
        if (ratio <= 0.75)
            return 3;
        return 4;
    }

    private void UpdateSelectedText(CalendarDayCell cell)
    {
        SelectedTitleText = $"{cell.Date.Year} 年 {cell.Date.Month} 月 {cell.Date.Day} 日";
        SelectedDetailText = cell.Reviews == 0
            ? "这一天没有复习记录，休息也是为了走得更远。"
            : $"复习 {cell.Reviews} 次 · 涉及 {cell.Cards} 张卡片 · 忘记 {cell.Lapses} 次";
    }
}