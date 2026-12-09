using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

public interface IReviewLogRepository
{
    void Add(ReviewLog log);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewLog>> GetSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewLog>> GetRecentAsync(int count, CancellationToken cancellationToken = default);
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}