using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Ebbinghaus.Infrastructure.Repositories;
using Ebbinghaus.Infrastructure.Settings;
using Ebbinghaus.Infrastructure.Storage;
using Microsoft.Data.Sqlite;

namespace Ebbinghaus.Infrastructure.Tests;

/// <summary>测试用固定时钟，避免 DateTimeOffset.UtcNow 带来的抖动。</summary>
internal sealed class FixedClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;

    public void Advance(TimeSpan delta) => UtcNow += delta;

    public void Set(DateTimeOffset value) => UtcNow = value;
}

/// <summary>
/// 每个测试一份独立的临时数据目录 + 真实 SQLite 库，用完删除。
/// 数据目录形如 %TEMP%\ebbinghaus-test-{guid}。
/// </summary>
internal sealed class TestDatabase : IAsyncDisposable
{
    public TestDatabase()
    {
        DataDirectory = Path.Combine(Path.GetTempPath(), "ebbinghaus-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);

        Paths = new AppDataPaths(DataDirectory);
        Clock = new FixedClock(new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero));
        Db = EbbinghausDbContextFactory.Create(Paths.DatabaseFilePath);

        Items = new MemoryItemRepository(Db);
        States = new ReviewStateRepository(Db);
        Logs = new ReviewLogRepository(Db);
        Decks = new DeckRepository(Db);
        Attachments = new AttachmentRepository(Db);
        Files = new LocalFileStorage(Paths.AttachmentsDirectory, Clock);
        Store = new EfSettingStore(Db, Clock);
    }

    public string DataDirectory { get; }

    public AppDataPaths Paths { get; }

    public FixedClock Clock { get; }

    public EbbinghausDbContext Db { get; }

    public MemoryItemRepository Items { get; }

    public ReviewStateRepository States { get; }

    public ReviewLogRepository Logs { get; }

    public DeckRepository Decks { get; }

    public AttachmentRepository Attachments { get; }

    public LocalFileStorage Files { get; }

    public EfSettingStore Store { get; }

    public Task InitializeAsync() => Db.Database.EnsureCreatedAsync();

    /// <summary>造一张卡片：标题、检索串、标签串、收藏与卡组都可指定。</summary>
    public static MemoryItem NewItem(
        string title,
        string searchText = "",
        string tagsCsv = "",
        bool isFavorite = false,
        Guid? deckId = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        ContentJson = "{\"kind\":0,\"front\":\"" + title + "\",\"back\":\"\"}",
        SearchText = searchText,
        TagsCsv = tagsCsv,
        IsFavorite = isFavorite,
        DeckId = deckId,
        CreatedAt = createdAt ?? new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero),
        UpdatedAt = updatedAt ?? new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero)
    };

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync().ConfigureAwait(false);
        SqliteConnection.ClearAllPools();

        try
        {
            if (Directory.Exists(DataDirectory))
                Directory.Delete(DataDirectory, recursive: true);
        }
        catch (IOException)
        {
            // 清理失败不影响断言结果
        }
    }
}