using System;
using System.Text;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Ebbinghaus.App.Views;

/// <summary>学习日历：7 列 6 行热力图。格子外观全部跟随当前主题，不使用硬编码色值。</summary>
public sealed partial class CalendarPage : Page, IShellPage
{
    private static readonly string[] WeekTitles = { "一", "二", "三", "四", "五", "六", "日" };

    /// <summary>文字对比度硬指标（WCAG AA）。非本月格的前景色按它挑。</summary>
    private const double MinimumContrast = 4.5;

    /// <summary>非本月格退后的程度：热力填充与边框压到这个比例。</summary>
    private const double OutsideMonthMute = 0.45;
    private const int CellCount = 42;

    private sealed record CellSlot(
        Border Border,
        TextBlock DayText,
        TextBlock CountText,
        SolidColorBrush FillBrush,
        SolidColorBrush StrokeBrush,
        SolidColorBrush DayBrush,
        SolidColorBrush CountBrush);

    private readonly TextBlock[] _headers = new TextBlock[7];
    private readonly CellSlot[] _slots = new CellSlot[CellCount];
    private bool _gridInitialized;

    private Color _accent;
    private Color _accentSoft;
    private Color _textPrimary;
    private Color _textSecondary;
    private Color _textTertiary;
    private Color _surface;
    private Color _onAccent;
    private Color _onAccentSecondary;
    private bool _loaded;
    private string? _monthKey;
    private string? _builtSignature;
    private int _direction;

    public CalendarViewModel ViewModel { get; } = new();

    public CalendarPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
        Unloaded += (_, _) => _loaded = false;
        ActualThemeChanged += (_, _) => BuildGrid();
        ViewModel.LayoutChanged += OnLayoutChanged;
        RefreshPalette();
    }

    public void OnPageActivated()
    {
        if (IsLoaded)
            _ = ActivateAsync();
    }

    public void OnPageDeactivated() => _loaded = false;

    /// <summary>与 Styles/Colors.xaml 中 AccentBrush / TextPrimaryBrush 保持一致的两套取值。</summary>
    private void RefreshPalette()
    {
        var dark = ActualTheme == ElementTheme.Dark;

        _accent = dark ? Color.FromArgb(255, 0xA2, 0xAD, 0xFF) : Color.FromArgb(255, 0x44, 0x59, 0xD3);
        _accentSoft = dark ? Color.FromArgb(255, 0x26, 0x2B, 0x45) : Color.FromArgb(255, 0xE7, 0xEB, 0xFF);
        _textPrimary = dark ? Color.FromArgb(255, 0xF2, 0xF4, 0xF8) : Color.FromArgb(255, 0x14, 0x16, 0x1C);
        _textSecondary = dark ? Color.FromArgb(255, 0xAE, 0xB5, 0xC4) : Color.FromArgb(255, 0x4E, 0x54, 0x63);
        _textTertiary = dark ? Color.FromArgb(255, 0xAE, 0xB3, 0xBE) : Color.FromArgb(255, 0x61, 0x65, 0x72);

        // 格子所在的卡片底（ContentSurfaceBrush）：非本月格要按「合成后的底色」挑可读前景，得先知道底是什么。
        _surface = dark ? Color.FromArgb(255, 0x24, 0x26, 0x2A) : Color.FromArgb(255, 0xF1, 0xF2, 0xF4);

        // 「最多」那一格是整格强调色。深色下强调色偏亮，白字只剩 3.2:1，所以那一格用深字。
        _onAccent = dark ? Color.FromArgb(255, 0x14, 0x16, 0x1C) : Colors.White;
        _onAccentSecondary = dark ? Color.FromArgb(255, 0x2B, 0x2F, 0x45) : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF);
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e) => _ = ActivateAsync();

    private async Task ActivateAsync()
    {
        if (_loaded)
            return;

        _loaded = true;

        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void OnLayoutChanged(object? sender, EventArgs e) => BuildGrid();

    /// <summary>
    /// 当前这 42 格画出来是什么样（主题 + 每格的日期 / 热力 / 选中态）。
    /// 签名没变就不必重建：重建一次要造 49 个元素，还要给每格算一遍对比度。
    /// </summary>
    private string BuildSignature()
    {
        var builder = new StringBuilder();
        builder.Append(ActualTheme).Append('|').Append(ViewModel.Days.Count).Append('|');

        foreach (var day in ViewModel.Days)
        {
            builder.Append(day.Date.Year).Append('-')
                   .Append(day.Date.Month).Append('-')
                   .Append(day.Date.Day).Append('/')
                   .Append(day.Level).Append('/')
                   .Append(day.Reviews).Append('/')
                   .Append(day.Cards).Append('/')
                   .Append(day.Lapses).Append('/')
                   .Append(day.IsCurrentMonth ? '1' : '0')
                   .Append(day.IsToday ? '1' : '0')
                   .Append(day.IsSelected ? '1' : '0')
                   .Append(';');
        }

        return builder.ToString();
    }

    /// <summary>根据 ViewModel.Days 原地更新 7 列 × 6 行格子（首帧建一次视觉树，后续换月/点选零新建元素）。</summary>
    private void BuildGrid()
    {
        RefreshPalette();

        var signature = BuildSignature();
        if (string.Equals(signature, _builtSignature, StringComparison.Ordinal))
            return;

        _builtSignature = signature;
        EnsureGridElements();

        // 只有月份真的换了才重播进场：点选某天、切换主题只原地改颜色和边框，不闪动
        var animate = !string.Equals(ViewModel.MonthText, _monthKey, StringComparison.Ordinal);
        var offsetX = _direction * 26;
        _monthKey = ViewModel.MonthText;
        _direction = 0;

        var headerBrush = new SolidColorBrush(_textSecondary);
        for (var index = 0; index < _headers.Length; index++)
            _headers[index].Foreground = headerBrush;

        var days = ViewModel.Days;
        for (var index = 0; index < CellCount; index++)
        {
            var slot = _slots[index];
            if (index >= days.Count)
            {
                slot.Border.Visibility = Visibility.Collapsed;
                slot.Border.Tag = null;
                continue;
            }

            slot.Border.Visibility = Visibility.Visible;
            UpdateCellSlot(slot, days[index]);
        }

        // 整张网格一次进场：首次初始化与换月每帧只动一层，且当前帧无需再创建 175 个 XAML 元素。
        if (animate)
            Motion.EnterFrom(CalendarGrid, offsetX, 0, 320);
    }

    private void EnsureGridElements()
    {
        if (_gridInitialized)
            return;

        _gridInitialized = true;
        CalendarGrid.Children.Clear();

        for (var index = 0; index < WeekTitles.Length; index++)
        {
            var header = new TextBlock
            {
                Text = WeekTitles[index],
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 8)
            };

            Grid.SetRow(header, 0);
            Grid.SetColumn(header, index);
            CalendarGrid.Children.Add(header);
            _headers[index] = header;
        }

        for (var index = 0; index < CellCount; index++)
        {
            var fillBrush = new SolidColorBrush(Colors.Transparent);
            var strokeBrush = new SolidColorBrush(Colors.Transparent);
            var dayBrush = new SolidColorBrush(_textPrimary);
            var countBrush = new SolidColorBrush(_textSecondary);

            var day = new TextBlock
            {
                FontSize = 14,
                Foreground = dayBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };

            var count = new TextBlock
            {
                FontSize = 11,
                Foreground = countBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom
            };

            var content = new Grid();
            content.Children.Add(day);
            content.Children.Add(count);

            var border = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = fillBrush,
                BorderBrush = strokeBrush,
                MinHeight = 52,
                Padding = new Thickness(10, 8, 10, 8),
                Child = content
            };
            border.Tapped += OnCellTapped;

            Grid.SetRow(border, (index / 7) + 1);
            Grid.SetColumn(border, index % 7);
            CalendarGrid.Children.Add(border);

            _slots[index] = new CellSlot(border, day, count, fillBrush, strokeBrush, dayBrush, countBrush);
        }
    }

    private void UpdateCellSlot(CellSlot slot, CalendarDayCell cell)
    {
        var level = Math.Clamp(cell.Level, 0, 4);
        var fillOpacity = level switch { 0 => 0.0, 1 => 0.16, 2 => 0.32, 3 => 0.55, _ => 0.92 };
        var strong = level >= 4;

        // 非本月格整格退后：热力填充与边框压到 45%。文字按这块格子合成后的实际底色挑（≥ 4.5:1）。
        var mute = cell.IsCurrentMonth ? 1d : OutsideMonthMute;
        var tint = fillOpacity * mute;

        if (level == 0)
        {
            slot.FillBrush.Color = cell.IsToday ? _accentSoft : Colors.Transparent;
            slot.FillBrush.Opacity = 1d;
        }
        else
        {
            slot.FillBrush.Color = _accent;
            slot.FillBrush.Opacity = tint;
        }

        var under = level == 0
            ? (cell.IsToday ? _accentSoft : _surface)
            : Composite(_surface, _accent, tint);

        var primary = Readable(under, cell.IsCurrentMonth
            ? (strong ? [_onAccent, _textPrimary] : [_textPrimary, _onAccent])
            : [_textTertiary, _textSecondary, _textPrimary, _onAccent]);

        var secondary = Readable(under, cell.IsCurrentMonth
            ? (strong ? [_onAccentSecondary, _textSecondary, _onAccent, _textPrimary] : [_textSecondary, _textPrimary, _onAccent])
            : [_textTertiary, _textSecondary, _onAccentSecondary, _onAccent, _textPrimary]);

        slot.StrokeBrush.Color = _accent;
        slot.StrokeBrush.Opacity = mute;
        slot.DayBrush.Color = primary;
        slot.CountBrush.Color = secondary;

        slot.Border.BorderThickness = new Thickness(cell.IsSelected ? 2 : (cell.IsToday ? 1 : 0));
        slot.Border.Tag = cell;

        slot.DayText.Text = cell.DayNumber.ToString();
        slot.DayText.FontWeight = cell.IsToday || cell.IsSelected ? FontWeights.Medium : FontWeights.Normal;
        slot.CountText.Text = cell.CountText;
    }

    /// <summary>把前景色按不透明度叠到底色上，得到这块格子实际的底色。</summary>
    private static Color Composite(Color under, Color over, double opacity)
    {
        byte Mix(byte from, byte to)
            => (byte)Math.Round(from + ((to - from) * opacity), MidpointRounding.AwayFromZero);

        return Color.FromArgb(255, Mix(under.R, over.R), Mix(under.G, over.G), Mix(under.B, over.B));
    }

    /// <summary>前景色自带不透明度时（「最多」格那行 80% 白），先把它叠到底色上，得到真正压在格子上的颜色。</summary>
    private static Color Effective(Color ink, Color under) => Composite(under, ink, ink.A / 255d);

    /// <summary>按底色挑第一个读得清（≥ 4.5:1）的前景色；都不达标时取对比度最高的那个。</summary>
    private static Color Readable(Color background, params Color[] candidates)
    {
        var best = candidates[0];
        var bestRatio = 0d;

        foreach (var candidate in candidates)
        {
            var ratio = Contrast(Effective(candidate, background), background);
            if (ratio >= MinimumContrast)
                return candidate;

            if (ratio > bestRatio)
            {
                best = candidate;
                bestRatio = ratio;
            }
        }

        // 调色板之外的两支极端色：热力填充落在中间调时（深色 3 档），主题里的文字色一支都够不着 4.5:1，
        // 只有纯白 / 纯黑能过线。它们排在最后，只有前面全都不达标才会被选中。
        foreach (var extreme in new[] { Colors.White, Color.FromArgb(255, 0, 0, 0) })
        {
            var ratio = Contrast(extreme, background);
            if (ratio >= MinimumContrast)
                return extreme;

            if (ratio > bestRatio)
            {
                best = extreme;
                bestRatio = ratio;
            }
        }

        return best;
    }

    /// <summary>WCAG 2.x 对比度。</summary>
    private static double Contrast(Color foreground, Color background)
    {
        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <summary>WCAG 2.x 相对亮度。</summary>
    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var srgb = value / 255d;
            return srgb <= 0.03928 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private async void OnCellTapped(object sender, TappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CalendarDayCell cell)
            return;

        await ViewModel.SelectDayAsync(cell);
    }

    private async void OnPreviousMonth(object sender, RoutedEventArgs e)
    {
        _direction = -1;
        await ViewModel.PreviousMonthCommand.ExecuteAsync(null);
    }

    private async void OnNextMonth(object sender, RoutedEventArgs e)
    {
        _direction = 1;
        await ViewModel.NextMonthCommand.ExecuteAsync(null);
    }

    private async void OnGoToday(object sender, RoutedEventArgs e)
    {
        await ViewModel.GoTodayCommand.ExecuteAsync(null);
    }
}