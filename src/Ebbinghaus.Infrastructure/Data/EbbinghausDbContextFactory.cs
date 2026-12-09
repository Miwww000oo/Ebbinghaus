using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Data;

/// <summary>按数据库文件路径创建上下文，供组合根、备份与测试复用。</summary>
public static class EbbinghausDbContextFactory
{
    /// <summary>用指定 SQLite 文件创建上下文；不做敏感数据日志，避免把卡片内容打进日志。</summary>
    public static EbbinghausDbContext Create(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
            throw new ArgumentException("数据库文件路径不能为空。", nameof(databasePath));

        var options = new DbContextOptionsBuilder<EbbinghausDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .EnableSensitiveDataLogging(false)
            .Options;

        return new EbbinghausDbContext(options);
    }
}