using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Settings;

/// <summary>键值设置的 EF 实现；SetAsync 走 upsert，重复写同一个键不会插重复行。</summary>
public sealed class EfSettingStore(EbbinghausDbContext db, IClock? clock = null) : ISettingStore
{
    private readonly IClock _clock = clock ?? new SystemClock();

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("设置键不能为空。", nameof(key));

        var entry = await db.SettingEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == key, cancellationToken)
            .ConfigureAwait(false);

        return entry?.Value;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("设置键不能为空。", nameof(key));

        var now = _clock.UtcNow;
        var entry = await db.SettingEntries
            .FirstOrDefaultAsync(x => x.Key == key, cancellationToken)
            .ConfigureAwait(false);

        if (entry is null)
        {
            db.SettingEntries.Add(new SettingEntry
            {
                Key = key,
                Value = value ?? string.Empty,
                UpdatedAt = now
            });
        }
        else
        {
            entry.Value = value ?? string.Empty;
            entry.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var entries = await db.SettingEntries
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
            map[entry.Key] = entry.Value;

        return map;
    }
}