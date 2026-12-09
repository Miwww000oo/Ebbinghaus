using Ebbinghaus.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Data;

/// <summary>
/// 应用数据库上下文。SQLite 单文件库，所有 DateTimeOffset 按 UTC 落库（README 约定）。
/// 表结构由 EnsureCreated 维护，后续如需迁移再引入 Migrations。
/// </summary>
public sealed class EbbinghausDbContext(DbContextOptions<EbbinghausDbContext> options) : DbContext(options)
{
    public DbSet<MemoryItem> MemoryItems => Set<MemoryItem>();
    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<ReviewState> ReviewStates => Set<ReviewState>();
    public DbSet<ReviewLog> ReviewLogs => Set<ReviewLog>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<SettingEntry> SettingEntries => Set<SettingEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<MemoryItem>(entity =>
        {
            entity.ToTable("MemoryItems");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Title).HasMaxLength(300).IsRequired();
            entity.Property(x => x.ContentJson).IsRequired();
            entity.Property(x => x.SearchText).IsRequired();
            entity.Property(x => x.TagsCsv).HasMaxLength(200);

            // 列表页默认按 UpdatedAt 倒序，软删除过滤与卡组/收藏筛选都走索引
            entity.HasIndex(x => x.UpdatedAt);
            entity.HasIndex(x => x.DeletedAt);
            entity.HasIndex(x => x.DeckId);
            entity.HasIndex(x => x.IsFavorite);
        });

        modelBuilder.Entity<Deck>(entity =>
        {
            entity.ToTable("Decks");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ColorHex).HasMaxLength(16).IsRequired();

            entity.HasIndex(x => x.SortOrder);
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<ReviewState>(entity =>
        {
            entity.ToTable("ReviewStates");

            // 与 MemoryItem 一对一共用主键：MemoryItemId 既是 PK 也是 FK
            entity.HasKey(x => x.MemoryItemId);
            entity.HasOne<MemoryItem>()
                .WithOne()
                .HasForeignKey<ReviewState>(x => x.MemoryItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.NextReviewAt);
            entity.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<ReviewLog>(entity =>
        {
            entity.ToTable("ReviewLogs");
            entity.HasKey(x => x.Id);

            // 统计只依赖日志，因此刻意不建级联外键：删卡后历史复习记录仍然保留
            entity.HasIndex(x => x.ReviewedAt);
            entity.HasIndex(x => x.MemoryItemId);
        });

        modelBuilder.Entity<Attachment>(entity =>
        {
            entity.ToTable("Attachments");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            entity.Property(x => x.RelativePath).HasMaxLength(500).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(128).IsRequired();

            entity.HasOne<MemoryItem>()
                .WithMany()
                .HasForeignKey(x => x.MemoryItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.MemoryItemId);
        });

        modelBuilder.Entity<SettingEntry>(entity =>
        {
            entity.ToTable("SettingEntries");
            entity.HasKey(x => x.Key);

            entity.Property(x => x.Key).HasMaxLength(128);
            entity.Property(x => x.Value).IsRequired();
        });
    }

    /// <summary>
    /// 全局时间转换：所有 DateTimeOffset 一律按 Unix 毫秒（INTEGER）落库。
    /// 默认的 TEXT 映射无法在 SQLite 上翻译 ORDER BY，而到期队列与列表页都需要服务端排序。
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<DateTimeOffset>()
            .HaveConversion<UnixMillisecondsDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>()
            .HaveConversion<NullableUnixMillisecondsDateTimeOffsetConverter>();
    }
}