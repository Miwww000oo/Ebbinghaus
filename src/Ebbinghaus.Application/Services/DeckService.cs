using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Services;

public sealed class DeckService(
    IDeckRepository decks,
    IMemoryItemRepository items,
    IClock clock) : IDeckService
{
    public async Task<IReadOnlyList<DeckInfo>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var list = await decks.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<DeckInfo>(list.Count);

        foreach (var deck in list.Where(x => x.DeletedAt is null).OrderBy(x => x.SortOrder).ThenBy(x => x.Name))
        {
            var count = await items.CountAsync(new MemoryItemQuery { DeckId = deck.Id, Take = 0 }, cancellationToken)
                .ConfigureAwait(false);
            result.Add(new DeckInfo(deck.Id, deck.Name, deck.ColorHex, count));
        }

        return result;
    }

    public async Task<DeckInfo> CreateAsync(string name, string colorHex = Deck.DefaultColorHex, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("卡组名称不能为空。");

        var now = clock.UtcNow;
        var deck = new Deck
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? Deck.DefaultColorHex : colorHex.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };

        decks.Add(deck);
        await decks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new DeckInfo(deck.Id, deck.Name, deck.ColorHex, 0);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var deck = await decks.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (deck is null || deck.DeletedAt is not null)
            return false;

        deck.DeletedAt = clock.UtcNow;
        deck.UpdatedAt = deck.DeletedAt.Value;
        deck.Version++;
        await decks.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}