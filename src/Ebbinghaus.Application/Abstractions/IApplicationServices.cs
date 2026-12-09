using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.Application.Abstractions;

public interface IMemoryItemService
{
    Task<IReadOnlyList<MemoryItemSummary>> SearchAsync(MemoryItemQuery query, CancellationToken cancellationToken = default);
    Task<int> CountAsync(MemoryItemQuery query, CancellationToken cancellationToken = default);
    Task<MemoryItemDetail?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MemoryItemDetail> CreateAsync(SaveCardRequest request, CancellationToken cancellationToken = default);
    Task<MemoryItemDetail> UpdateAsync(Guid id, SaveCardRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> ToggleFavoriteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> ResetScheduleAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetTagsAsync(CancellationToken cancellationToken = default);
    Task<string> ImportImageAsync(string sourcePath, CancellationToken cancellationToken = default);
}

public interface IReviewService
{
    /// <summary>今日队列 = 已到期 + 新卡（受每日新卡上限约束）。</summary>
    Task<IReadOnlyList<ReviewCard>> GetQueueAsync(int limit = 200, CancellationToken cancellationToken = default);

    Task<ReviewReceipt> SubmitAsync(Guid memoryItemId, ReviewRating rating, int elapsedMilliseconds = 0, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReviewForecast>> GetForecastAsync(Guid memoryItemId, CancellationToken cancellationToken = default);

    Task<int> CountDueAsync(CancellationToken cancellationToken = default);
    Task<int> CountNewAsync(CancellationToken cancellationToken = default);
}

public interface IStatisticsService
{
    Task<StudyStatistics> GetSnapshotAsync(int days = 14, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DailyStudyStat>> GetCalendarAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

public sealed record DeckInfo(Guid Id, string Name, string ColorHex, int CardCount);

public interface IDeckService
{
    Task<IReadOnlyList<DeckInfo>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<DeckInfo> CreateAsync(string name, string colorHex = "#4456C7", CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>设置项持久化形态（键值表）。</summary>
public sealed record AppSettings
{
    public string Theme { get; init; } = "System";
    public int DailyGoal { get; init; } = 20;
    public int NewCardsPerDay { get; init; } = 10;
    public bool StartWithReview { get; init; }

    public static AppSettings Default { get; } = new();
}

public interface ISettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}

public sealed record BackupResult(string FilePath, long SizeBytes, int AttachmentCount, int CardCount);

public interface IBackupService
{
    /// <summary>把数据库与附件打包成 zip（含 manifest.json）。</summary>
    Task<BackupResult> ExportAsync(string targetZipPath, CancellationToken cancellationToken = default);

    /// <summary>恢复：校验 manifest → 备份当前数据 → 覆盖数据库与附件。</summary>
    Task RestoreAsync(string zipPath, CancellationToken cancellationToken = default);

    /// <summary>恢复前自动生成的当前数据快照路径。</summary>
    Task<string> CreateSafetySnapshotAsync(CancellationToken cancellationToken = default);
}