using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Abstractions;

public interface IDeckRepository
{
    Task<IReadOnlyList<Deck>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Deck?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    void Add(Deck deck);
    void Remove(Deck deck);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IAttachmentRepository
{
    Task<IReadOnlyList<Attachment>> GetForItemAsync(Guid memoryItemId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Attachment>> GetAllAsync(CancellationToken cancellationToken = default);
    void Add(Attachment attachment);
    void Remove(Attachment attachment);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}