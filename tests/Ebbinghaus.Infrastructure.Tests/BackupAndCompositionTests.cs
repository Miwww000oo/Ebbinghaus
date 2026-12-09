using System.IO.Compression;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Backup;
using Ebbinghaus.Infrastructure.Composition;
using Ebbinghaus.Infrastructure.Data;
using Ebbinghaus.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Tests;

/// <summary>备份往返与组合根的端到端测试。</summary>
public sealed class BackupAndCompositionTests
{
    [Fact]
    public async Task Backup_ExportThenRestoreRoundTrip()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), "ebbinghaus-test-" + Guid.NewGuid().ToString("N"));
        var paths = new AppDataPaths(dataDirectory);
        var clock = new FixedClock(new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero));

        try
        {
            Guid keptId;
            await using (var db = EbbinghausDbContextFactory.Create(paths.DatabaseFilePath))
            {
                await db.Database.EnsureCreatedAsync();
                var item = new MemoryItem
                {
                    Title = "备份卡",
                    SearchText = "backup",
                    ContentJson = "{\"front\":\"备份卡\"}"
                };
                db.MemoryItems.Add(item);
                await db.SaveChangesAsync();
                keptId = item.Id;
            }

            var files = new LocalFileStorage(paths.AttachmentsDirectory, clock);
            var attachmentRelative = await files.SaveBytesAsync(new byte[] { 1, 2, 3, 4 }, "photo.png");

            var service = new ZipBackupService(paths, clock);
            var zipPath = Path.Combine(paths.BackupsDirectory, "manual.zip");
            var result = await service.ExportAsync(zipPath);

            Assert.True(File.Exists(result.FilePath));
            Assert.Equal(1, result.CardCount);
            Assert.Equal(1, result.AttachmentCount);
            Assert.True(result.SizeBytes > 0);

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                Assert.NotNull(archive.GetEntry("ebbinghaus.db"));
                Assert.NotNull(archive.GetEntry("manifest.json"));
                Assert.Contains(archive.Entries, e => e.FullName.StartsWith("attachments/", StringComparison.Ordinal));
            }

            // 破坏当前数据：删卡、删附件
            await using (var db = EbbinghausDbContextFactory.Create(paths.DatabaseFilePath))
            {
                db.MemoryItems.Remove(await db.MemoryItems.FirstAsync());
                await db.SaveChangesAsync();
            }

            await files.DeleteAsync(attachmentRelative);
            Assert.False(files.Exists(attachmentRelative));

            await service.RestoreAsync(zipPath);

            await using (var db = EbbinghausDbContextFactory.Create(paths.DatabaseFilePath))
            {
                Assert.Equal(1, await db.MemoryItems.CountAsync());
                Assert.Equal(keptId, (await db.MemoryItems.FirstAsync()).Id);
            }

            Assert.True(files.Exists(attachmentRelative));
            Assert.NotEmpty(Directory.GetFiles(paths.BackupsDirectory, "snapshot-*.zip"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(dataDirectory, recursive: true);
            }
            catch (IOException)
            {
                // 清理失败不影响断言结果
            }
        }
    }
    [Fact]
    public async Task Composition_CreatesCardAndCompletesReviewFlow()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), "ebbinghaus-test-" + Guid.NewGuid().ToString("N"));
        var clock = new FixedClock(new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero));

        try
        {
            await using var services = EbbinghausServices.Create(dataDirectory, clock);
            await services.InitializeAsync();

            var detail = await services.MemoryItems.CreateAsync(new SaveCardRequest
            {
                Kind = MemoryContentKind.QuestionAnswer,
                Front = "1 + 1 = ?",
                Back = "2",
                Tags = new[] { "数学" }
            });

            Assert.Equal("1 + 1 = ?", detail.Content.Front);
            Assert.Equal(1, await services.MemoryItems.CountAsync(MemoryItemQuery.All));

            var queue = await services.Reviews.GetQueueAsync();
            Assert.Single(queue);
            Assert.True(queue[0].IsNew);

            var receipt = await services.Reviews.SubmitAsync(detail.Id, ReviewRating.Good);
            Assert.Equal(ReviewRating.Good, receipt.Rating);
            Assert.True(receipt.NextReviewAt > clock.UtcNow);

            var stats = await services.Statistics.GetSnapshotAsync();
            Assert.Equal(1, stats.TotalCards);
            Assert.Equal(1, stats.ReviewedToday);

            Assert.Contains("数学", await services.MemoryItems.GetTagsAsync());

            await services.Settings.SaveAsync(new AppSettings { DailyGoal = 30 });
            Assert.Equal(30, (await services.Settings.LoadAsync()).DailyGoal);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(dataDirectory, recursive: true);
            }
            catch (IOException)
            {
                // 清理失败不影响断言结果
            }
        }
    }
}