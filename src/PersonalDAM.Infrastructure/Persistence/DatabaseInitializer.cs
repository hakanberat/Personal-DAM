using Microsoft.EntityFrameworkCore;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Infrastructure.Storage;

namespace PersonalDAM.Infrastructure.Persistence;

public sealed class DatabaseInitializer(IDbContextFactory<PersonalDamDbContext> factory, AppPaths paths) : IDatabaseInitializer
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        paths.EnsureDirectories();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys=ON;", cancellationToken);
    }
}
