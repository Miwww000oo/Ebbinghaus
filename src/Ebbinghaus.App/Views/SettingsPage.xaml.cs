using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace Ebbinghaus.App.Views;

/// <summary>设置：外观、学习计划、数据目录与备份恢复。</summary>
public sealed partial class SettingsPage : Page, IShellPage
{
    private bool _ready;
    private bool _activating;
    private double _thumbX;
    private Storyboard? _thumbStoryboard;

    public SettingsViewModel ViewModel { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    public void OnPageActivated()
    {
        if (IsLoaded)
            _ = ActivateAsync();
    }

    public void OnPageDeactivated()
    {
        _ready = false;
        ThemeHelper.ThemeApplied -= OnExternalThemeApplied;
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e) => OnPageDeactivated();

    private void OnExternalThemeApplied(object? sender, ElementTheme theme)
        => ViewModel.SyncTheme(theme);

    private void OnPageLoaded(object sender, RoutedEventArgs e) => _ = ActivateAsync();

    private async Task ActivateAsync()
    {
        if (_activating)
            return;

        _activating = true;
        try
        {
            // 载入期间控件回写事件全部忽略，避免刚进来就覆盖已保存的设置。
            _ready = false;
            ThemeHelper.ThemeApplied -= OnExternalThemeApplied;
            ThemeHelper.ThemeApplied += OnExternalThemeApplied;

            if (ViewModel.LoadCommand.CanExecute(null))
                await ViewModel.LoadCommand.ExecuteAsync(null);

            MaterialText.Text = MaterialHelper.BackdropText
                + Environment.NewLine + GlassSupport.StatusText;
            ToolTipService.SetToolTip(MaterialText, MaterialHelper.BuildDiagnostics());

            _ready = true;
        }
        finally
        {
            _activating = false;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.ThemeIndex))
            MoveThemeThumb(ViewModel.ThemeIndex, animate: _ready);
    }

    private async void OnThemeSegmentClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || (sender as FrameworkElement)?.Tag is not string tag || !int.TryParse(tag, out var index))
            return;

        if (index == ViewModel.ThemeIndex)
            return;

        await ViewModel.ApplyThemeAsync(index);
    }

    private void OnThemeSegmentsSizeChanged(object sender, SizeChangedEventArgs e)
        => MoveThemeThumb(ViewModel.ThemeIndex, animate: false);

    /// <summary>分段控件的滑块：三段等宽，选中胶囊带回弹地滑到目标段。</summary>
    private void MoveThemeThumb(int index, bool animate)
    {
        var segment = ThemeSegments.ActualWidth / 3;
        if (segment <= 0)
            return;

        ThemeSegSystem.Opacity = index == 0 ? 1 : 0.6;
        ThemeSegLight.Opacity = index == 1 ? 1 : 0.6;
        ThemeSegDark.Opacity = index == 2 ? 1 : 0.6;

        var target = segment * index;
        var startX = _thumbX;
        if (_thumbStoryboard is not null)
        {
            startX = ThemeThumbOffset.X;
            _thumbStoryboard.Stop();
            _thumbStoryboard = null;
            ThemeThumbOffset.X = startX;
        }

        if (!animate || !MaterialHelper.AnimationsEnabled || Math.Abs(target - startX) < 0.5)
        {
            ThemeThumbOffset.X = target;
            _thumbX = target;
            return;
        }

        // 弹簧曲线，与导航胶囊滑动同一套手感；连点时从当前实时位置平滑转向。
        var storyboard = new Storyboard();
        var animation = Motion.SpringFrames(startX, target, 360, 0, Motion.Bouncy);
        Storyboard.SetTarget(animation, ThemeThumbOffset);
        Storyboard.SetTargetProperty(animation, "X");
        storyboard.Children.Add(animation);

        _thumbX = target;
        _thumbStoryboard = storyboard;
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_thumbStoryboard, storyboard))
                return;

            _thumbStoryboard = null;
            ThemeThumbOffset.X = _thumbX;
            storyboard.Stop();
        };

        storyboard.Begin();
    }

    private async void OnDailyGoalChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_ready || double.IsNaN(args.NewValue))
            return;

        if (Math.Abs(args.NewValue - ViewModel.DailyGoal) < 0.001)
            return;

        await ViewModel.ApplyDailyGoalAsync(args.NewValue);
    }

    private async void OnNewCardsChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_ready || double.IsNaN(args.NewValue))
            return;

        if (Math.Abs(args.NewValue - ViewModel.NewCardsPerDay) < 0.001)
            return;

        await ViewModel.ApplyNewCardsPerDayAsync(args.NewValue);
    }

    private async void OnStartWithReviewToggled(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not ToggleSwitch toggle)
            return;

        if (toggle.IsOn == ViewModel.StartWithReview)
            return;

        await ViewModel.ApplyStartWithReviewAsync(toggle.IsOn);
    }

    private void OnCopyDataDirectory(object sender, RoutedEventArgs e) => CopyText(ViewModel.DataDirectory);

    private void OnCopyAttachmentsDirectory(object sender, RoutedEventArgs e)
        => CopyText(ViewModel.AttachmentsDirectory);

    private void CopyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "—")
            return;

        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
            ViewModel.ShowNotice("路径已复制到剪贴板。");
        }
        catch (Exception ex)
        {
            ViewModel.ShowNotice("复制失败：" + ex.Message);
        }
    }

    private async void OnExportBackup(object sender, RoutedEventArgs e)
    {
        var suggested = "Ebbinghaus-" + DateTime.Now.ToString("yyyyMMdd-HHmm");
        var path = await PickerHelper.PickSaveZipAsync(suggested);

        if (string.IsNullOrWhiteSpace(path))
            return;

        await ViewModel.ExportBackupAsync(path);
    }

    private async void OnRestoreBackup(object sender, RoutedEventArgs e)
    {
        var path = await PickerHelper.PickOpenZipAsync();

        if (string.IsNullOrWhiteSpace(path))
            return;

        var dialog = new ContentDialog
        {
            Title = "从备份恢复？",
            Content = "恢复会覆盖当前数据目录中的卡片与附件，且需要重新启动应用才会完全生效。",
            PrimaryButtonText = "恢复",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        await ViewModel.RestoreBackupAsync(path);
    }

    private void OnNoticeClosed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.IsNoticeOpen = false;
}