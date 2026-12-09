using System;
using System.IO;
using System.Threading.Tasks;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Infrastructure.Composition;

namespace Ebbinghaus.App;

/// <summary>
/// 应用级服务定位器：App 启动时创建组合根，页面通过这里取服务。
/// 只在 App.InitializeAsync 完成后可用（MainWindow 在初始化完成前用遮罩挡住页面）。
/// </summary>
public static class AppServices
{
    private static EbbinghausServices? _services;

    public static bool IsReady => _services is not null;

    public static EbbinghausServices Services =>
        _services ?? throw new InvalidOperationException("数据服务尚未初始化完成。");

    /// <summary>启动时读入的设置缓存，写回时同步更新。</summary>
    public static AppSettings CurrentSettings { get; internal set; } = AppSettings.Default;

    public static IFileStorage Files => Services.Files;

    public static IMemoryItemService MemoryItems => Services.MemoryItems;

    public static IReviewService Reviews => Services.Reviews;

    public static IStatisticsService Statistics => Services.Statistics;

    public static IDeckService Decks => Services.Decks;

    public static ISettingsService SettingsStore => Services.Settings;

    public static IBackupService Backups => Services.Backups;

    public static async Task InitializeAsync()
    {
        if (_services is not null)
            return;

        var services = EbbinghausServices.Create();
        await services.InitializeAsync();
        _services = services;
        CurrentSettings = await services.Settings.LoadAsync();
    }

    public static async Task SaveSettingsAsync(AppSettings settings)
    {
        CurrentSettings = settings;
        await Services.Settings.SaveAsync(settings);
    }

    /// <summary>数据目录：优先取组合根暴露的 Paths.DataDirectory，取不到就按附件目录回退。</summary>
    public static string DataDirectory
    {
        get
        {
            try
            {
                var services = _services;
                if (services is not null)
                {
                    var paths = services.GetType().GetProperty("Paths")?.GetValue(services);
                    var directory = paths?.GetType().GetProperty("DataDirectory")?.GetValue(paths) as string;
                    if (!string.IsNullOrWhiteSpace(directory))
                        return directory!;
                }
            }
            catch
            {
                // 反射只是兜底，不参与主流程。
            }

            try
            {
                var root = Files.RootDirectory;
                var parent = Path.GetDirectoryName(root);
                return string.IsNullOrWhiteSpace(parent) ? root : parent!;
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    public static async ValueTask DisposeAsync()
    {
        if (_services is null)
            return;

        await _services.DisposeAsync();
        _services = null;
    }
}