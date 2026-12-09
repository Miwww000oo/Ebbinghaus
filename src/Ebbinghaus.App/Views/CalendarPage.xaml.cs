using System;
using Ebbinghaus.App.ViewModels;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Ebbinghaus.App.Views;

/// <summary>学习日历：7 列 6 行热力图，格子颜色按当日复习量分 5 档。</summary>
public sealed partial class CalendarPage : Page
{
    private static readonly string[] WeekTitles = { "一", "二", "三", "四", "五", "六", "日" };

    private static readonly SolidColorBrush[] LevelBrushes =
    {
        new(Color.FromArgb(255, 0xEE, 0xF2, 0xFF)),
        new(Color.FromArgb(255, 0xC7, 0xD2, 0xFE)),
        new(Color.FromArgb(255, 0x93, 0xA5, 0xF0)),
        new(Color.FromArgb(255, 0x65, 0x77, 0xDC)),
        new(Color.FromArgb(255, 0x44, 0x56, 0xC7))
    };

    private static readonly SolidColorBrush AccentBrush = new(Color.FromArgb(255, 0x44, 0x56, 0xC7));
    private static readonly SolidColorBrush DarkTextBrush = new(Color.FromArgb(255, 0x2B, 0x2F, 0x3F));
    private static readonly SolidColorBrush LightTextBrush = new(Color.FromArgb(255, 0xFF, 0xFF, 0xFF));

    private bool _loaded;

    public CalendarViewModel ViewModel { get; } = new();

    public CalendarPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
        ViewModel.LayoutChanged += OnLayoutChanged;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
            return;

        _loaded = true;

        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);

        BuildGrid();
    }

    private void OnLayoutChanged(object? sender, EventArgs e) => BuildGrid();

    /// <summary>根据 ViewModel.Days 重建 7 列 × 6 行的格子。</summary>
    private void BuildGrid()
    {
        CalendarGrid.Children.Clear();

        for (var index = 0; index < WeekTitles.Length; index++)
        {
            var header = new TextBlock
            {
                Text = WeekTitles[index],
                FontSize = 11,
                Opacity = 0.65,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Grid.SetRow(header, 0);
            Grid.SetColumn(header, index);
            CalendarGrid.Children.Add(header);
        }

        var days = ViewModel.Days;
        for (var index = 0; index < days.Count; index++)
        {
            var border = CreateCell(days[index]);
            Grid.SetRow(border, (index / 7) + 1);
            Grid.SetColumn(border, index % 7);
            CalendarGrid.Children.Add(border);
        }
    }    private Border CreateCell(CalendarDayCell cell)
    {
        var level = Math.Clamp(cell.Level, 0, LevelBrushes.Length - 1);

        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = LevelBrushes[level],
            BorderBrush = AccentBrush,
            BorderThickness = new Thickness(cell.IsSelected ? 2 : (cell.IsToday ? 1 : 0)),
            MinHeight = 44,
            Padding = new Thickness(8, 6, 8, 6),
            Opacity = cell.IsCurrentMonth ? 1 : 0.45,
            Tag = cell
        };

        var textBrush = level >= 3 ? LightTextBrush : DarkTextBrush;

        var day = new TextBlock
        {
            Text = cell.DayNumber.ToString(),
            FontSize = 13,
            Foreground = textBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (cell.IsToday)
            day.FontWeight = FontWeights.SemiBold;

        var count = new TextBlock
        {
            Text = cell.CountText,
            FontSize = 11,
            Foreground = textBrush,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };

        var content = new Grid();
        content.Children.Add(day);
        content.Children.Add(count);

        border.Child = content;
        border.Tapped += OnCellTapped;
        return border;
    }

    private async void OnCellTapped(object sender, TappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CalendarDayCell cell)
            return;

        await ViewModel.SelectDayAsync(cell);
        BuildGrid();
    }

    private async void OnPreviousMonth(object sender, RoutedEventArgs e)
    {
        await ViewModel.PreviousMonthCommand.ExecuteAsync(null);
        BuildGrid();
    }

    private async void OnNextMonth(object sender, RoutedEventArgs e)
    {
        await ViewModel.NextMonthCommand.ExecuteAsync(null);
        BuildGrid();
    }

    private async void OnGoToday(object sender, RoutedEventArgs e)
    {
        await ViewModel.GoTodayCommand.ExecuteAsync(null);
        BuildGrid();
    }
}