using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Microsoft.UI.Xaml;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class SettingsViewModel : ViewModelBase
{
    private bool _suppress;

    public ObservableCollection<string> ThemeOptions { get; } = new() { "跟随系统", "浅色", "深色" };

    [ObservableProperty]
    private int themeIndex;

    [ObservableProperty]
    private double dailyGoal = 20;

    [ObservableProperty]
    private double newCardsPerDay = 10;

    [ObservableProperty]
    private bool startWithReview;

    [ObservableProperty]
    private string dataDirectory = "—";

    [ObservableProperty]
    private string attachmentsDirectory = "—";

    [ObservableProperty]
    private string versionText = "1.0.0";

    [ObservableProperty]
    private string noticeMessage = string.Empty;

    [ObservableProperty]
    private bool isNoticeOpen;

    [ObservableProperty]
    private string backupHintText = "导出包含数据库、附件与 manifest 的 zip 压缩包。";

    [RelayCommand]
    private async Task LoadAsync()
    {
        ClearError();
        _suppress = true;

        try
        {
            var settings = await AppServices.SettingsStore.LoadAsync();
            AppServices.CurrentSettings = settings;

            ThemeIndex = ThemeHelper.ToIndex(settings.Theme);
            DailyGoal = Math.Clamp(settings.DailyGoal, 1, 500);
            NewCardsPerDay = Math.Clamp(settings.NewCardsPerDay, 0, 200);
            StartWithReview = settings.StartWithReview;

            DataDirectory = AppServices.DataDirectory;
            try
            {
                AttachmentsDirectory = AppServices.Files.RootDirectory;
            }
            catch
            {
                AttachmentsDirectory = "—";
            }

            VersionText = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        }
        catch (Exception ex)
        {
            Report(ex, "读取设置失败：");
        }
        finally
        {
            _suppress = false;
        }
    }

    /// <summary>同步外部（如侧边栏主题按钮）发起的主题切换，只更新界面选中态不重复落盘。</summary>
    public void SyncTheme(ElementTheme theme)
        => ThemeIndex = ThemeHelper.ToIndex(ThemeHelper.ToSetting(theme));

    public async Task ApplyThemeAsync(int index)
    {
        ThemeIndex = index;
        ThemeHelper.Apply(ThemeHelper.FromIndex(index));
        await PersistAsync();
    }

    public async Task ApplyDailyGoalAsync(double value)
    {
        DailyGoal = Math.Clamp(Math.Round(value), 1, 500);
        await PersistAsync();
    }

    public async Task ApplyNewCardsPerDayAsync(double value)
    {
        NewCardsPerDay = Math.Clamp(Math.Round(value), 0, 200);
        await PersistAsync();
    }

    public async Task ApplyStartWithReviewAsync(bool value)
    {
        StartWithReview = value;
        await PersistAsync();
    }

    private async Task PersistAsync()
    {
        if (_suppress)
            return;

        ClearError();
        try
        {
            var settings = new AppSettings
            {
                Theme = ThemeHelper.FromIndex(ThemeIndex),
                DailyGoal = (int)Math.Clamp(Math.Round(DailyGoal), 1, 500),
                NewCardsPerDay = (int)Math.Clamp(Math.Round(NewCardsPerDay), 0, 200),
                StartWithReview = StartWithReview
            };

            await AppServices.SaveSettingsAsync(settings);
        }
        catch (Exception ex)
        {
            Report(ex, "保存设置失败：");
        }
    }

    public async Task ExportBackupAsync(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            return;

        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            var result = await AppServices.Backups.ExportAsync(targetPath);
            ShowNotice($"备份完成：{result.CardCount} 张卡片、{result.AttachmentCount} 个附件，共 {TextFormat.FormatSize(result.SizeBytes)}。\n{result.FilePath}");
        }
        catch (Exception ex)
        {
            Report(ex, "导出备份失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    public async Task RestoreBackupAsync(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath))
            return;

        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            await AppServices.Backups.RestoreAsync(zipPath);
            ShowNotice("恢复完成。请关闭并重新启动应用，数据才会完全生效。");
        }
        catch (Exception ex)
        {
            Report(ex, "恢复备份失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    public void ShowNotice(string message)
    {
        NoticeMessage = message;
        IsNoticeOpen = true;
    }
}