using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

public interface IReviewStateRepository
{
    Task<ReviewState?> GetAsync(Guid memoryItemId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewState>> GetByItemIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReviewState>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 到期队列：NextReviewAt &lt;= until，按到期时间升序。
    /// 复习卡最多 limit 张、新卡最多 maxNew 张，两类各占各的名额——
    /// 共用一个 Take 窗口的话，一次录入大批新卡会把到期复习卡整个挤出队列。
    /// </summary>
    Task<IReadOnlyList<ReviewState>> GetDueAsync(DateTimeOffset until, int limit, int maxNew, CancellationToken cancellationToken = default);

    Task<int> CountDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default);

    /// <summary>已到期的新卡数，用来把「今日待复习」压到每日新卡上限以内。</summary>
    Task<int> CountNewDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default);

    Task<int> CountNewAsync(CancellationToken cancellationToken = default);

    void Add(ReviewState state);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}