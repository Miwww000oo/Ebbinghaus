using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Data;

public sealed class DatabaseInitializer(EbbinghausDbContext db)
{
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        db.Database.EnsureCreatedAsync(cancellationToken);
}
