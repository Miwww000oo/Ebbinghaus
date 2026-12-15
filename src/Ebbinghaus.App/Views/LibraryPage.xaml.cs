using System;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>知识库：搜索 / 标签 / 收藏筛选 + 卡片列表 + 进入编辑或删除。</summary>
public sealed partial class LibraryPage : Page, IShellPage
{
    /// <summary>搜索胶囊一行里的最小宽度：TextBox 的 MinWidth 200 + 胶囊内边距 2×2。</summary>
    private const double SearchMinWidth = 204;

    /// <summary>筛选条各段之间的列间距。</summary>
    private const double FilterColumnGap = 12;

    /// <summary>页面进场淡入的时长（<see cref="Motion.EnterPage"/> 里是 180ms），留 20ms 余量。</summary>
    private const int EnterFadeMs = 200;

    /// <summary>「下拉 + 开关」与「操作按钮」量不到宽度时的兜底（实测约 320 / 241）。</summary>
    private const double PickersFallbackWidth = 320;
    private const double ActionsFallbackWidth = 241;

    /// <summary>筛选条的三档布局。</summary>
    private const int FilterModeWide = 0;      // 一行：搜索 + 下拉开关 + 操作按钮
    private const int FilterModeTwoRows = 1;   // 两行：搜索 / 下拉开关 + 操作按钮
    private const int FilterModeThreeRows = 2; // 三行：搜索 / 下拉开关 / 操作按钮

    private bool _loaded;
    private bool _hasInitialLoad;
    private bool _prewarming;
    private Task? _loadTask;
    private bool _suppressFilterRefresh;
    private int _keywordVersion;
    private int _filterMode = FilterModeWide;
    private double _pickersWidth;
    private double _actionsWidth;

    public LibraryViewModel ViewModel { get; } = new();

    public LibraryPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
        Unloaded += (_, _) => _loaded = false;
    }

    internal void BeginPrewarm() => _prewarming = true;

    public void OnPageActivated()
    {
        _prewarming = false;
        if (IsLoaded)
            _ = ActivateAsync();
    }

    public void OnPageDeactivated() => _loaded = false;

    private void OnFilterSizeChanged(object sender, SizeChangedEventArgs e)
    {
        MeasureFilterSegments();
        ApplyFilterMode(e.NewSize.Width);
    }

    /// <summary>
    /// 量「下拉 + 开关」与「操作按钮」各自要占的宽度。两个容器都钉了
    /// <c>HorizontalAlignment="Left"</c>，所以无论落在哪一列，量到的都是内容宽而不是整行宽。
    /// </summary>
    private void MeasureFilterSegments()
    {
        _pickersWidth = FilterPickers.ActualWidth > 0 ? FilterPickers.ActualWidth : PickersFallbackWidth;
        _actionsWidth = FilterActions.ActualWidth > 0 ? FilterActions.ActualWidth : ActionsFallbackWidth;
    }

    /// <summary>
    /// 按筛选条的可用宽度选一档布局。原来只有「一行 / 两行」，窄到连两行都放不下时
    /// 第二行仍然向右溢出、「新建卡片」被挤出页面（KNOWN-ISSUES 第 7 条）；现在多一档三行。
    ///
    /// 三档各自需要的宽度（星号列要能容下落在它里面的那一段）：
    /// · 一行：搜索 204 + 下拉开关 + 操作按钮 + 两个列间距；
    /// · 两行：max(搜索 204, 下拉开关) + 操作按钮 + 两个列间距；
    /// · 三行：max(搜索 204, 下拉开关, 操作按钮)，此时列间距关掉，星号列吃满整行。
    /// </summary>
    private void ApplyFilterMode(double gridWidth)
    {
        var gaps = FilterColumnGap * 2;

        var mode = gridWidth >= SearchMinWidth + _pickersWidth + _actionsWidth + gaps
            ? FilterModeWide
            : gridWidth >= Math.Max(SearchMinWidth, _pickersWidth) + _actionsWidth + gaps
                ? FilterModeTwoRows
                : FilterModeThreeRows;

        if (mode == _filterMode)
            return;

        _filterMode = mode;

        var wide = mode == FilterModeWide;
        var twoRows = mode == FilterModeTwoRows;

        Grid.SetRow(FilterPickers, wide ? 0 : 1);
        Grid.SetColumn(FilterPickers, wide ? 1 : 0);

        Grid.SetRow(FilterActions, wide ? 0 : (twoRows ? 1 : 2));
        Grid.SetColumn(FilterActions, wide ? 2 : (twoRows ? 1 : 0));
        Grid.SetColumnSpan(FilterActions, twoRows ? 2 : 1);

        // 三行时第二、三列是空的，留着列间距等于白扔 24px，星号列会窄一截。
        FilterGrid.ColumnSpacing = mode == FilterModeThreeRows ? 0 : FilterColumnGap;

        // 行距用 Margin 而不是 RowSpacing：宽屏下第二、三行是空的，加 RowSpacing 会在筛选条下面多出一截空白。
        FilterPickers.Margin = wide ? new Thickness(0) : new Thickness(0, FilterColumnGap, 0, 0);
        FilterActions.Margin = mode == FilterModeThreeRows ? new Thickness(0, FilterColumnGap, 0, 0) : new Thickness(0);
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        if (_prewarming)
            return;

        _ = ActivateAsync();
    }

    internal async Task PrewarmAsync()
    {
        if (_hasInitialLoad)
        {
            _prewarming = false;
            return;
        }

        if (!IsLoaded)
        {
            var loaded = new TaskCompletionSource();
            void OnLoadedOnce(object s, RoutedEventArgs e)
            {
                Loaded -= OnLoadedOnce;
                loaded.TrySetResult();
            }

            Loaded += OnLoadedOnce;
            if (!IsLoaded)
                await loaded.Task;
            else
                Loaded -= OnLoadedOnce;
        }

        await YieldLowPriorityAsync();

        var task = _loadTask ??= ViewModel.PrewarmAsync();
        try
        {
            await task;
            _hasInitialLoad = true;
        }
        finally
        {
            if (ReferenceEquals(_loadTask, task))
                _loadTask = null;
        }

        await WaitForNextFrameAsync();
        MeasureFilterSegments();
        ApplyFilterMode(FilterGrid.ActualWidth);
        // 等 ListView 的视口与虚拟化缓冲行完成真实帧的排版与合成提交后再允许折叠，避免残留未实体化的行拖到首次点击帧。
        await WaitForNextFrameAsync();
        await WaitForNextFrameAsync();
        _prewarming = false;
    }

    private async Task ActivateAsync()
    {
        if (_loaded)
            return;

        _loaded = true;

        var pending = _loadTask;
        if (pending is not null)
        {
            // 后台预热进行中用户就点进知识库：直接接力等待剩余几行装完，不清空重来。
            await pending;
            _hasInitialLoad = true;
        }
        else if (!_hasInitialLoad)
        {
            // 冷进入（尚未预热）：先让淡入播完，页面骨架（筛选条 + 列表面板）先上屏，再逐行构建列表。
            if (Motion.Enabled)
                await Task.Delay(EnterFadeMs);

            if (ViewModel.LoadCommand.CanExecute(null))
            {
                var task = ViewModel.LoadCommand.ExecuteAsync(null);
                _loadTask = task;
                try
                {
                    await task;
                    _hasInitialLoad = true;
                }
                finally
                {
                    if (ReferenceEquals(_loadTask, task))
                        _loadTask = null;
                }
            }
        }
        else
        {
            // 已完成预热或再次切回：视觉容器与全部折射画刷均常驻在树上，直接异步校验数据差异（未变动时零重建）。
            if (ViewModel.LoadCommand.CanExecute(null))
                await ViewModel.LoadCommand.ExecuteAsync(null);
        }

        // 第一次 SizeChanged 时控件可能还没量出宽度（那时用的是兜底值），布局落定后按实测值再判一次。
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            MeasureFilterSegments();
            ApplyFilterMode(FilterGrid.ActualWidth);
        });
    }

    private Task YieldLowPriorityAsync()
    {
        var tcs = new TaskCompletionSource();
        if (!DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => tcs.TrySetResult()))
            tcs.TrySetResult();

        return tcs.Task;
    }

    private static async Task WaitForNextFrameAsync()
    {
        var rendered = new TaskCompletionSource();
        void OnRendered(object? sender, object e) => rendered.TrySetResult();
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendered;
        try
        {
            await Task.WhenAny(rendered.Task, Task.Delay(60));
        }
        finally
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendered;
        }
    }

    private async void OnKeywordChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
            ViewModel.Keyword = box.Text ?? string.Empty;

        var version = ++_keywordVersion;
        if (!_loaded || _suppressFilterRefresh)
            return;

        // 连续打字留 120ms 轻量防抖，避免每敲一个键都清空列表重播入场动效。
        await Task.Delay(120);
        if (version == _keywordVersion && _loaded && !_suppressFilterRefresh)
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnTagChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo)
            ViewModel.SelectedTag = combo.SelectedItem as string;

        if (_loaded && !_suppressFilterRefresh)
        {
            _keywordVersion++;
            await ViewModel.RefreshCommand.ExecuteAsync(null);
        }
    }

    private async void OnFavoriteToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle)
            ViewModel.OnlyFavorite = toggle.IsOn;

        if (_loaded && !_suppressFilterRefresh)
        {
            _keywordVersion++;
            await ViewModel.RefreshCommand.ExecuteAsync(null);
        }
    }

    private async void OnClearFilters(object sender, RoutedEventArgs e)
    {
        _keywordVersion++;
        _suppressFilterRefresh = true;
        try
        {
            KeywordBox.Text = string.Empty;
            ViewModel.ResetFilters();
        }
        finally
        {
            _suppressFilterRefresh = false;
        }

        await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
        => await ViewModel.RefreshCommand.ExecuteAsync(null);

    private void OnCreateCard(object sender, RoutedEventArgs e)
        => App.MainWindow?.ShowEditor(null);

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CardRow row)
            App.MainWindow?.ShowEditor(row.Id);
    }

    private async void OnToggleFavorite(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CardRow row)
            await ViewModel.ToggleFavoriteAsync(row);
    }

    private async void OnDeleteCard(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CardRow row)
            return;

        var dialog = new ContentDialog
        {
            Title = "删除这张卡片？",
            Content = $"「{row.Title}」以及它的复习记录会被一起删除，无法恢复。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.DeleteAsync(row);
    }
}