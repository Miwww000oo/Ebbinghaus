using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Infrastructure.Data;
using Ebbinghaus.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Tests;

/// <summary>附件存储与设置的集成测试。</summary>
public sealed class StorageAndSettingsTests
{
    [Fact]
    public async Task LocalFileStorage_ImportSaveDeleteAndBlocksTraversal()
    {
        await using var db = new TestDatabase();

        var source = Path.Combine(db.DataDirectory, "source.png");
        await File.WriteAllBytesAsync(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 });

        var relative = await db.Files.ImportAsync(source);
        Assert.Contains("/", relative);
        Assert.DoesNotContain("\\", relative);
        Assert.True(db.Files.Exists(relative));

        var root = Path.GetFullPath(db.Paths.AttachmentsDirectory);
        Assert.StartsWith(root, db.Files.ResolvePath(relative), StringComparison.OrdinalIgnoreCase);

        var savedText = await db.Files.SaveBytesAsync(new byte[] { 1, 2, 3 }, "note.txt");
        Assert.EndsWith(".txt", savedText, StringComparison.OrdinalIgnoreCase);
        Assert.True(db.Files.Exists(savedText));

        var autoDetected = await db.Files.SaveBytesAsync(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "noext");
        Assert.EndsWith(".jpg", autoDetected, StringComparison.OrdinalIgnoreCase);

        Assert.Throws<UnauthorizedAccessException>(() => db.Files.ResolvePath("../escape.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => db.Files.ResolvePath("2025/03/../../../escape.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => db.Files.ResolvePath("C:\\Windows\\win.ini"));

        await db.Files.DeleteAsync("2025/03/not-exists.bin");
        await db.Files.DeleteAsync(savedText);
        Assert.False(db.Files.Exists(savedText));
    }

    [Fact]
    public async Task SettingStore_UpsertsAndSettingsServiceFallsBackToDefaults()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var service = new SettingsService(db.Store);

        var defaults = await service.LoadAsync();
        Assert.Equal("System", defaults.Theme);
        Assert.Equal(20, defaults.DailyGoal);
        Assert.Equal(10, defaults.NewCardsPerDay);
        Assert.False(defaults.StartWithReview);

        await db.Store.SetAsync("theme", "Dark");
        await db.Store.SetAsync("theme", "Light");
        await db.Store.SetAsync("dailyGoal", "9999");
        await db.Store.SetAsync("newCardsPerDay", "-5");
        await db.Store.SetAsync("startWithReview", "true");

        Assert.Equal(1, await db.Db.SettingEntries.CountAsync(x => x.Key == "theme"));

        var loaded = await service.LoadAsync();
        Assert.Equal("Light", loaded.Theme);
        Assert.Equal(500, loaded.DailyGoal);
        Assert.Equal(0, loaded.NewCardsPerDay);
        Assert.True(loaded.StartWithReview);

        await service.SaveAsync(new AppSettings
        {
            Theme = "紫罗兰",
            DailyGoal = 0,
            NewCardsPerDay = 500,
            StartWithReview = false
        });

        var afterSave = await service.LoadAsync();
        Assert.Equal("System", afterSave.Theme);
        Assert.Equal(1, afterSave.DailyGoal);
        Assert.Equal(200, afterSave.NewCardsPerDay);
        Assert.False(afterSave.StartWithReview);

        await db.Store.SetAsync("dailyGoal", "不是数字");
        Assert.Equal(20, (await service.LoadAsync()).DailyGoal);
    }

    [Fact]
    public async Task DatabaseStartup_ReadsExistingSettingsWithoutCreatingDatabase()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        await db.Store.SetAsync("theme", "Dark");
        await db.Store.SetAsync("dailyGoal", "36");
        await db.Store.SetAsync("newCardsPerDay", "8");
        await db.Store.SetAsync("startWithReview", "true");

        var settings = await DatabaseStartup.TryReadSettingsAsync(db.Paths.DatabaseFilePath);

        Assert.NotNull(settings);
        Assert.Equal("Dark", settings!["theme"]);
        Assert.Equal("36", settings["dailyGoal"]);
        Assert.Equal("8", settings["newCardsPerDay"]);
        Assert.Equal("true", settings["startWithReview"]);
    }

    [Fact]
    public async Task DatabaseStartup_ReturnsNullForMissingDatabase()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), "ebbinghaus-missing-" + Guid.NewGuid().ToString("N"), "ebbinghaus.db");

        var settings = await DatabaseStartup.TryReadSettingsAsync(databasePath);

        Assert.Null(settings);
        Assert.False(File.Exists(databasePath));
    }
}