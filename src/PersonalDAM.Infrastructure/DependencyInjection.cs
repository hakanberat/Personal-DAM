using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Infrastructure.Media;
using PersonalDAM.Infrastructure.Persistence;
using PersonalDAM.Infrastructure.Scanning;
using PersonalDAM.Infrastructure.Settings;
using PersonalDAM.Infrastructure.Storage;

namespace PersonalDAM.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPersonalDamInfrastructure(this IServiceCollection services, string? localAppData = null)
    {
        var paths = new AppPaths(localAppData);
        paths.EnsureDirectories();
        services.AddSingleton(paths);
        services.AddSingleton<CatalogScanGate>();
        services.AddPooledDbContextFactory<PersonalDamDbContext>(options =>
            options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = paths.DatabasePath, ForeignKeys = true }.ConnectionString));
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<IThumbnailService, WindowsThumbnailService>();
        services.AddSingleton<IMediaCatalog, MediaCatalog>();
        services.AddSingleton<IMediaMetadataReader, WindowsMediaMetadataReader>();
        services.AddSingleton<IMediaScanner, MediaScanner>();
        services.AddSingleton<IApplicationSettingsService, ApplicationSettingsService>();
        services.AddSingleton<IBackupService, DatabaseBackupService>();
        services.AddSingleton<IDuplicateDetectionService, DuplicateDetectionService>();
        services.AddSingleton<IMediaWatcherService, MediaWatcherService>();
        services.AddSingleton<IMediaPlaybackService, WindowsMediaPlaybackService>();
        return services;
    }
}
