using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Ebbinghaus.Infrastructure.Backup;

/// <summary>
/// 只读打开 SQLite 文件做轻量统计。备份服务因此不依赖 DbContext，
/// 即使调用方已经释放了应用服务，也能完成「导出 / 安全快照」这类只读操作。
/// </summary>
internal static class SqliteBackupInspector
{
    /// <summary>统计未软删除的卡片数量；库文件或表不存在时返回 0。</summary>
    public static async Task<int> CountActiveCardsAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(databasePath) || !File.Exists(databasePath))
            return 0;

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM \"MemoryItems\" WHERE \"DeletedAt\" IS NULL";
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

            return result is null or DBNull ? 0 : Convert.ToInt32(result, CultureInfo.InvariantCulture);
        }
        catch (SqliteException)
        {
            // 老库或半成品库没有 MemoryItems 表时按 0 处理，不阻断备份
            return 0;
        }
    }
}