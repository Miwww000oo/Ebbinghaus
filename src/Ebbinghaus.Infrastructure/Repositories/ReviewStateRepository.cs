using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Repositories;

/// <summary>调度状态仓储。到期队列按 NextReviewAt 升序，新卡按 Status = New 计数。</summary>
public sealed class ReviewStateRepository(EbbinghausDbContext db) : IReviewStateRepository
{
    public Task<ReviewState?> GetAsync(Guid memoryItemId, CancellationToken cancellationToken = default) =>
        db.ReviewStates.FirstOrDefaultAsync(x => x.MemoryItemId == memoryItemId, cancellationToken);

    public async Task<IReadOnlyList<ReviewState>> GetByItemIdsAsync(
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
            return Array.Empty<ReviewState>();

        return await db.ReviewStates
            .AsNoTracking()
            .Where(x => itemIds.Contains(x.MemoryItemId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReviewState>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.ReviewStates.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReviewState>> GetDueAsync(
        DateTimeOffset until,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
            return Array.Empty<ReviewState>();

        return await db.ReviewStates
            .AsNoTracking()
            .Where(x => x.NextReviewAt <= until)
            .OrderBy(x => x.NextReviewAt)
            .ThenBy(x => x.MemoryItemId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountDueAsync(DateTimeOffset until, CancellationToken cancellationToken = default) =>
        db.ReviewStates.CountAsync(x => x.NextReviewAt <= until, cancellationToken);

    public Task<int> CountNewAsync(CancellationToken cancellationToken = default) =>
        db.ReviewStates.CountAsync(x => x.Status == ReviewCardStatus.New, cancellationToken);

    public void Add(ReviewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        db.ReviewStates.Add(state);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}