using Microsoft.Data.Sqlite;

namespace Ebbinghaus.Infrastructure.Data;

/// <summary>
/// 启动快路径：已有数据库时用原生 SQLite 只读设置表，不触发 EF 模型构建。
/// 首次建库、库文件为空或设置表不存在时返回 null，由调用方回退到 EnsureCreated + EF。
/// </summary>
public static class DatabaseStartup
{
    public static async Task<IReadOnlyDictionary<string, string>?> TryReadSettingsAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
            throw new ArgumentException("数据库文件路径不能为空。", nameof(databasePath));

        if (!File.Exists(databasePath) || new FileInfo(databasePath).Length == 0)
            return null;

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString();

        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            if (!await TableExistsAsync(connection, "SettingEntries", cancellationToken).ConfigureAwait(false))
                return null;

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT \"Key\", \"Value\" FROM \"SettingEntries\";";

            var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                settings[reader.GetString(0)] = reader.GetString(1);

            return settings;
        }
        catch (SqliteException)
        {
            // 损坏、加密或暂时不可用时交回 EF 路径，由原流程给出错误或完成初始化。
            return null;
        }
    }

    private static async Task<bool> TableExistsAsync(
        SqliteConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", tableName);

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result) > 0;
    }
}
