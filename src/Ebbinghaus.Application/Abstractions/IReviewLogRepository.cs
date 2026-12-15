using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

/// <summary>全量日志聚合，统计页的「总复习 / 留存率 / 平均用时」直接用这三个数。</summary>
public sealed record ReviewLogTotals(int Total, int Recalled, double AverageElapsedMilliseconds);

public interface IReviewLogRepository
{
    void Add(ReviewLog log);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewLog>> GetSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewLog>> GetRecentAsync(int count, CancellationToken cancellationToken = default);
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>全量聚合。走 SQL 计数/求平均，不把日志实体拉进内存。</summary>
    Task<ReviewLogTotals> GetTotalsAsync(CancellationToken cancellationToken = default);
}