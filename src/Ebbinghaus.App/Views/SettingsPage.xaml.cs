using System;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace Ebbinghaus.App.Views;

/// <summary>设置：外观、学习计划、数据目录与备份恢复。</summary>
public sealed partial class SettingsPage : Page
{
    private bool _ready;

    public SettingsViewModel ViewModel { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);

        // 载入期间控件回写事件全部忽略，避免刚进来就覆盖已保存的设置。
        _ready = true;
    }

    private async void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || sender is not ComboBox combo || combo.SelectedIndex < 0)
            return;

        if (combo.SelectedIndex == ViewModel.ThemeIndex)
            return;

        await ViewModel.ApplyThemeAsync(combo.SelectedIndex);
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
    }    private void OnCopyDataDirectory(object sender, RoutedEventArgs e) => CopyText(ViewModel.DataDirectory);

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