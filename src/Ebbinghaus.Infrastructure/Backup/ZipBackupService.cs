using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.Data.Sqlite;

namespace Ebbinghaus.Infrastructure.Backup;

/// <summary>备份包清单，恢复前用它校验来源与版本。</summary>
public sealed record BackupManifest
{
    public int Version { get; init; } = ZipBackupService.ManifestVersion;
    public DateTimeOffset ExportedAt { get; init; }
    public int CardCount { get; init; }
    public int AttachmentCount { get; init; }
    public string AppVersion { get; init; } = "1.0.0";
}

/// <summary>
/// zip 备份：数据库用 VACUUM INTO 生成一致性快照（失败退化文件复制），连同 attachments 目录与 manifest.json 打包。
/// 恢复顺序固定为：解包 → 校验清单 → 生成安全快照 → 覆盖数据库与附件 → 清理临时目录。
/// </summary>
public sealed class ZipBackupService(
    AppDataPaths paths,
    IClock clock) : IBackupService
{
    public const int ManifestVersion = 1;

    private const string DatabaseEntryName = "ebbinghaus.db";
    private const string ManifestEntryName = "manifest.json";
    private const string AttachmentsEntryPrefix = "attachments/";

    public async Task<BackupResult> ExportAsync(string targetZipPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetZipPath))
            throw new ArgumentException("备份目标路径不能为空。", nameof(targetZipPath));

        if (!File.Exists(paths.DatabaseFilePath))
            throw new InvalidOperationException("数据库尚未创建，无法导出备份。请先初始化应用数据。");

        var targetFullPath = Path.GetFullPath(targetZipPath);
        Directory.CreateDirectory(Path.GetDirectoryName(targetFullPath)!);

        var cardCount = await SqliteBackupInspector.CountActiveCardsAsync(paths.DatabaseFilePath, cancellationToken).ConfigureAwait(false);
        var attachmentFiles = CollectAttachmentFiles();
        var exportedAt = clock.UtcNow;

        var workDirectory = Path.Combine(paths.TempDirectory, "export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDirectory);

        try
        {
            var snapshotPath = Path.Combine(workDirectory, "snapshot.db");
            await CreateDatabaseSnapshotAsync(snapshotPath, cancellationToken).ConfigureAwait(false);

            if (File.Exists(targetFullPath))
                File.Delete(targetFullPath);

            using (var archive = ZipFile.Open(targetFullPath, ZipArchiveMode.Create))
            {
                archive.CreateEntryFromFile(snapshotPath, DatabaseEntryName, CompressionLevel.Optimal);

                foreach (var file in attachmentFiles)
                    archive.CreateEntryFromFile(file.FullPath, file.EntryName, CompressionLevel.Optimal);

                var manifest = new BackupManifest
                {
                    Version = ManifestVersion,
                    ExportedAt = exportedAt,
                    CardCount = cardCount,
                    AttachmentCount = attachmentFiles.Count,
                    AppVersion = ResolveAppVersion()
                };

                var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                await using var stream = manifestEntry.Open();
                await JsonSerializer.SerializeAsync(stream, manifest, MemoryContentCodec.Options, cancellationToken)
                    .ConfigureAwait(false);
            }

            var size = new FileInfo(targetFullPath).Length;
            return new BackupResult(targetFullPath, size, attachmentFiles.Count, cardCount);
        }
        finally
        {
            TryDeleteDirectory(workDirectory);
        }
    }

    /// <summary>导出到 BackupsDirectory\snapshot-yyyyMMdd-HHmmss.zip；同名冲突时追加序号。</summary>
    public async Task<string> CreateSafetySnapshotAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(paths.BackupsDirectory);

        var stamp = clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var snapshotPath = Path.Combine(paths.BackupsDirectory, $"snapshot-{stamp}.zip");

        var index = 1;
        while (File.Exists(snapshotPath))
        {
            snapshotPath = Path.Combine(paths.BackupsDirectory, $"snapshot-{stamp}-{index}.zip");
            index++;
        }

        await ExportAsync(snapshotPath, cancellationToken).ConfigureAwait(false);
        return snapshotPath;
    }
    public async Task RestoreAsync(string zipPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(zipPath))
            throw new ArgumentException("备份文件路径不能为空。", nameof(zipPath));

        var sourceFullPath = Path.GetFullPath(zipPath);
        if (!File.Exists(sourceFullPath))
            throw new FileNotFoundException($"备份文件不存在：{sourceFullPath}", sourceFullPath);

        var workDirectory = Path.Combine(paths.TempDirectory, "restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDirectory);

        try
        {
            ZipFile.ExtractToDirectory(sourceFullPath, workDirectory, overwriteFiles: true);
            _ = ReadManifest(workDirectory);

            var extractedDatabase = Path.Combine(workDirectory, DatabaseEntryName);
            if (!File.Exists(extractedDatabase))
                throw new InvalidDataException("备份包内缺少数据库文件，无法恢复。");

            // 先给当前数据留一份安全快照，再覆盖
            await CreateSafetySnapshotAsync(cancellationToken).ConfigureAwait(false);

            SqliteConnection.ClearAllPools();
            await ReplaceDatabaseAsync(extractedDatabase, cancellationToken).ConfigureAwait(false);
            ReplaceAttachments(Path.Combine(workDirectory, "attachments"));
        }
        finally
        {
            TryDeleteDirectory(workDirectory);
        }
    }

    /// <summary>VACUUM INTO 生成一致性快照；任何 SQLite/IO 失败都退化为文件复制。</summary>
    private async Task CreateDatabaseSnapshotAsync(string destinationPath, CancellationToken cancellationToken)
    {
        if (File.Exists(destinationPath))
            File.Delete(destinationPath);

        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = paths.DatabaseFilePath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString();

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using (var checkpoint = connection.CreateCommand())
            {
                checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                await checkpoint.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var vacuum = connection.CreateCommand();
            vacuum.CommandText = $"VACUUM INTO '{destinationPath.Replace("'", "''", StringComparison.Ordinal)}'";
            await vacuum.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or InvalidOperationException)
        {
            File.Copy(paths.DatabaseFilePath, destinationPath, overwrite: true);
        }

        if (!File.Exists(destinationPath))
            throw new InvalidOperationException("生成数据库快照失败，未能写出快照文件。");
    }

    private async Task ReplaceDatabaseAsync(string extractedDatabase, CancellationToken cancellationToken)
    {
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var sidecar = paths.DatabaseFilePath + suffix;
            if (File.Exists(sidecar))
                File.Delete(sidecar);
        }

        // 少量重试：刚释放的连接偶尔还会占用文件句柄
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                File.Copy(extractedDatabase, paths.DatabaseFilePath, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 3)
            {
                await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>清空附件目录后按备份内容重建；包内没有 attachments 时只清空不重建。</summary>
    private void ReplaceAttachments(string extractedAttachmentsDirectory)
    {
        Directory.CreateDirectory(paths.AttachmentsDirectory);
        foreach (var file in Directory.EnumerateFiles(paths.AttachmentsDirectory, "*", SearchOption.AllDirectories))
            File.Delete(file);
        foreach (var directory in Directory.EnumerateDirectories(paths.AttachmentsDirectory, "*", SearchOption.AllDirectories)
                     .OrderByDescending(x => x.Length))
            Directory.Delete(directory, recursive: false);

        if (!Directory.Exists(extractedAttachmentsDirectory))
            return;

        foreach (var file in Directory.EnumerateFiles(extractedAttachmentsDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(extractedAttachmentsDirectory, file);
            var destination = Path.Combine(paths.AttachmentsDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private static BackupManifest ReadManifest(string workDirectory)
    {
        var manifestPath = Path.Combine(workDirectory, ManifestEntryName);
        if (!File.Exists(manifestPath))
            throw new InvalidDataException("备份包缺少 manifest.json，无法校验备份来源。");

        BackupManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), MemoryContentCodec.Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("备份清单 manifest.json 不是合法 JSON。", ex);
        }

        if (manifest is null)
            throw new InvalidDataException("备份清单为空，无法校验。");

        if (manifest.Version < 1 || manifest.Version > ManifestVersion)
            throw new InvalidDataException($"备份清单版本 {manifest.Version} 不受支持。");

        return manifest;
    }

    private List<AttachmentFile> CollectAttachmentFiles()
    {
        var result = new List<AttachmentFile>();
        if (!Directory.Exists(paths.AttachmentsDirectory))
            return result;

        foreach (var file in Directory.EnumerateFiles(paths.AttachmentsDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(paths.AttachmentsDirectory, file).Replace('\\', '/');
            result.Add(new AttachmentFile(file, AttachmentsEntryPrefix + relative));
        }

        return result;
    }

    private static string ResolveAppVersion() =>
        typeof(ZipBackupService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响备份结果
        }
        catch (UnauthorizedAccessException)
        {
            // 同上
        }
    }

    private sealed record AttachmentFile(string FullPath, string EntryName);
}