using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Infrastructure.Backup;
using Ebbinghaus.Infrastructure.Data;
using Ebbinghaus.Infrastructure.Repositories;
using Ebbinghaus.Infrastructure.Settings;
using Ebbinghaus.Infrastructure.Storage;

namespace Ebbinghaus.Infrastructure.Composition;

/// <summary>
/// 组合根：UI 只认这一个入口。所有仓储与服务共享同一个 DbContext，
/// 由本类负责初始化数据库与释放上下文，调用方不要自己再 new 一套。
/// </summary>
public sealed class EbbinghausServices : IAsyncDisposable
{
    private readonly IClock _clock;
    private bool _disposed;

    private EbbinghausServices(AppDataPaths paths, EbbinghausDbContext db, IClock clock)
    {
        Paths = paths;
        Db = db;
        _clock = clock;

        var itemRepository = new MemoryItemRepository(db);
        var stateRepository = new ReviewStateRepository(db);
        var logRepository = new ReviewLogRepository(db);
        var deckRepository = new DeckRepository(db);

        Files = new LocalFileStorage(paths.AttachmentsDirectory, clock);
        SettingStore = new EfSettingStore(db, clock);
        Scheduler = new Sm2ReviewScheduler();
        Settings = new SettingsService(SettingStore);

        MemoryItems = new MemoryItemService(itemRepository, stateRepository, Files, clock);
        Reviews = new ReviewService(itemRepository, stateRepository, logRepository, Scheduler, clock, Settings);
        Statistics = new StatisticsService(itemRepository, Reviews, logRepository, clock);
        Decks = new DeckService(deckRepository, itemRepository, clock);
        Backups = new ZipBackupService(paths, clock);
    }

    /// <summary>按数据目录创建完整服务图；dataDirectory 为空时用 %LOCALAPPDATA%\Ebbinghaus。</summary>
    public static EbbinghausServices Create(string? dataDirectory = null, IClock? clock = null)
    {
        var paths = new AppDataPaths(string.IsNullOrWhiteSpace(dataDirectory) ? AppDataPaths.DefaultDataDirectory : dataDirectory);
        var db = EbbinghausDbContextFactory.Create(paths.DatabaseFilePath);
        return new EbbinghausServices(paths, db, clock ?? new SystemClock());
    }

    public AppDataPaths Paths { get; }

    public EbbinghausDbContext Db { get; }

    public IFileStorage Files { get; }

    public IMemoryItemService MemoryItems { get; }

    public IReviewService Reviews { get; }

    public IStatisticsService Statistics { get; }

    public IDeckService Decks { get; }

    public ISettingsService Settings { get; }

    public IBackupService Backups { get; }

    public IReviewScheduler Scheduler { get; }

    /// <summary>设置存储的底层实现，供测试或迁移工具直接读写原始键值。</summary>
    public ISettingStore SettingStore { get; }

    /// <summary>首次启动建库；已有库时是空操作。</summary>
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        Db.Database.EnsureCreatedAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        await Db.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}