using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Repositories;

/// <summary>卡组仓储。软删除的卡组不出现在列表里。</summary>
public sealed class DeckRepository(EbbinghausDbContext db) : IDeckRepository
{
    public async Task<IReadOnlyList<Deck>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.Decks
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public Task<Deck?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Decks.FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken);

    public void Add(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        db.Decks.Add(deck);
    }

    public void Remove(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        db.Decks.Remove(deck);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}