using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Repositories;

/// <summary>附件元数据仓储。文件本体由 <see cref="Storage.LocalFileStorage"/> 负责。</summary>
public sealed class AttachmentRepository(EbbinghausDbContext db) : IAttachmentRepository
{
    public async Task<IReadOnlyList<Attachment>> GetForItemAsync(
        Guid memoryItemId,
        CancellationToken cancellationToken = default) =>
        await db.Attachments
            .AsNoTracking()
            .Where(x => x.MemoryItemId == memoryItemId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Attachment>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.Attachments
            .AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

    public void Add(Attachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        db.Attachments.Add(attachment);
    }

    public void Remove(Attachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        db.Attachments.Remove(attachment);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}