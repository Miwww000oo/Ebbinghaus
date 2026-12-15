using System;
using System.Threading;
using System.Threading.Tasks;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.Infrastructure.Composition;
using Ebbinghaus.Infrastructure.Data;
using Ebbinghaus.Infrastructure.Settings;

namespace Ebbinghaus.App;

/// <summary>
/// 应用级服务定位器：App 启动时创建组合根，页面通过这里取服务。
/// 只在 App.InitializeAsync 完成后可用（MainWindow 在初始化完成前用遮罩挡住页面）。
/// </summary>
public static class AppServices
{
    private static readonly SemaphoreSlim InitializationGate = new(1, 1);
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
        await InitializationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_services is not null)
                return;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var services = EbbinghausServices.Create(Environment.GetEnvironmentVariable("EBBINGHAUS_DATA_DIR"));
            FrameProbe.Note($"启动 · 组合根 {watch.ElapsedMilliseconds} ms");

            // 已有数据库时只做两件事：原生 SQLite 读设置、后台预热 EF 模型。
            // 不再每次启动都跑 EnsureCreated（它会先构建整套 EF 模型），首次查询也不会因此卡住 UI。
            var fastSettings = await DatabaseStartup
                .TryReadSettingsAsync(services.Paths.DatabaseFilePath)
                .ConfigureAwait(false);

            if (fastSettings is not null)
            {
                _services = services;
                CurrentSettings = SettingsService.FromMap(fastSettings);
                FrameProbe.Note($"启动 · 设置快路径 {watch.ElapsedMilliseconds} ms");

                _ = services.Db.Model;
                await WarmCommonQueriesAsync(services).ConfigureAwait(false);
                FrameProbe.Note($"启动 · 模型预热 {watch.ElapsedMilliseconds} ms");
                return;
            }

            await services.InitializeAsync().ConfigureAwait(false);
            FrameProbe.Note($"启动 · 建库 {watch.ElapsedMilliseconds} ms");

            _services = services;
            CurrentSettings = await services.Settings.LoadAsync().ConfigureAwait(false);
            await WarmCommonQueriesAsync(services).ConfigureAwait(false);
            FrameProbe.Note($"启动 · 读设置 {watch.ElapsedMilliseconds} ms");
        }
        finally
        {
            InitializationGate.Release();
        }
    }

    /// <summary>
    /// 在启动后台线程预先触发首页与知识库的核心 EF Core LINQ 表达式编译，
    /// 避免首次切页时在 UI 线程同步编译查询树（Microsoft.Data.Sqlite 为同步读取）。
    /// </summary>
    private static async Task WarmCommonQueriesAsync(EbbinghausServices services)
    {
        try
        {
            _ = await services.MemoryItems.GetTagsAsync().ConfigureAwait(false);
            var warmQuery = new MemoryItemQuery { Take = 1, Sort = MemoryItemSort.UpdatedDesc };
            _ = await services.MemoryItems.SearchAsync(warmQuery).ConfigureAwait(false);
            _ = await services.MemoryItems.CountAsync(warmQuery).ConfigureAwait(false);
            _ = await services.Statistics.GetSnapshotAsync(7).ConfigureAwait(false);
        }
        catch
        {
            // 预热失败不影响后续正常查询。
        }
    }

    public static async Task SaveSettingsAsync(AppSettings settings)
    {
        await Services.Settings.SaveAsync(settings);
        CurrentSettings = settings;
    }

    /// <summary>数据目录：直接取组合根暴露的 Paths.DataDirectory，未初始化时返回空串。</summary>
    public static string DataDirectory => _services?.Paths.DataDirectory ?? string.Empty;

    public static async ValueTask DisposeAsync()
    {
        if (_services is null)
            return;

        await _services.DisposeAsync();
        _services = null;
    }
}