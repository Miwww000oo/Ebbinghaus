using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Repositories;

/// <summary>复习日志仓储。统计与日历只读这张表，日志写入后不再修改。</summary>
public sealed class ReviewLogRepository(EbbinghausDbContext db) : IReviewLogRepository
{
    public void Add(ReviewLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        db.ReviewLogs.Add(log);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);

    /// <summary>取出某时刻之后（含）的日志，按时间正序，便于按天分桶。</summary>
    public async Task<IReadOnlyList<ReviewLog>> GetSinceAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default) =>
        await db.ReviewLogs
            .AsNoTracking()
            .Where(x => x.ReviewedAt >= since)
            .OrderBy(x => x.ReviewedAt)
            .ToListAsync(cancellationToken);

    /// <summary>最近若干条日志，按时间倒序。</summary>
    public async Task<IReadOnlyList<ReviewLog>> GetRecentAsync(
        int count,
        CancellationToken cancellationToken = default)
    {
        if (count <= 0)
            return Array.Empty<ReviewLog>();

        return await db.ReviewLogs
            .AsNoTracking()
            .OrderByDescending(x => x.ReviewedAt)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        db.ReviewLogs.CountAsync(cancellationToken);

    public async Task<ReviewLogTotals> GetTotalsAsync(CancellationToken cancellationToken = default)
    {
        var row = await db.ReviewLogs
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Recalled = g.Count(x => x.Rating >= 1),
                Average = g.Average(x => (double)x.ElapsedMilliseconds)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? new ReviewLogTotals(0, 0, 0)
            : new ReviewLogTotals(row.Total, row.Recalled, row.Average);
    }
}