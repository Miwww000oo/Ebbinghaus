using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

public interface IReviewStateRepository
{
    Task<ReviewState?> GetAsync(Guid memoryItemId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewState>> GetByItemIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewState>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>到期队列：NextReviewAt &lt;= until，按到期时间升序。</summary>
    Task<IReadOnlyList<ReviewState>> GetDueAsync(DateTimeOffset until, int limit, CancellationToken cancellationToken = default);

    Task<int> CountDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default);
    Task<int> CountNewAsync(CancellationToken cancellationToken = default);

    void Add(ReviewState state);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}