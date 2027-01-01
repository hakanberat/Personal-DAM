using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Data.Sqlite;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Infrastructure;

namespace PersonalDAM.Tests;

internal sealed class TestEnvironment : IAsyncDisposable
{
    private ServiceProvider? _provider;
    private bool _cleanup = true;
    private string? _movedSource;

    private TestEnvironment(string root, string sourceRoot) { Root = root; SourceRoot = sourceRoot; }
    public string Root { get; }
    public string SourceRoot { get; }
    public IMediaCatalog Catalog => Provider.GetRequiredService<IMediaCatalog>();
    public IMediaScanner Scanner => Provider.GetRequiredService<IMediaScanner>();
    public IDuplicateDetectionService Duplicates => Provider.GetRequiredService<IDuplicateDetectionService>();
    public IBackupService Backup => Provider.GetRequiredService<IBackupService>();
    public IThumbnailService Thumbnails => Provider.GetRequiredService<IThumbnailService>();
    private ServiceProvider Provider => _provider ?? throw new ObjectDisposedException(nameof(TestEnvironment));

    public static async Task<TestEnvironment> CreateAsync(bool useNativeMetadata = false, IMediaMetadataReader? reader = null)
    {
        var repositoryRoot = FindRepositoryRoot();
        var root = Path.Combine(repositoryRoot, "TestResults", "Runs", "isolated", Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "Source");
        Directory.CreateDirectory(source);
        return await ReopenAsync(root, source, useNativeMetadata, reader);
    }

    public static async Task<TestEnvironment> ReopenAsync(string root, string sourceRoot, bool useNativeMetadata = false, IMediaMetadataReader? reader = null)
    {
        var environment = new TestEnvironment(root, sourceRoot);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPersonalDamInfrastructure(root);
        if (!useNativeMetadata)
        {
            services.RemoveAll<IMediaMetadataReader>();
            services.AddSingleton<IMediaMetadataReader>(reader ?? new FakeMetadataReader());
        }
        environment._provider = services.BuildServiceProvider();
        await environment.Provider.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        return environment;
    }

    public void TrackMovedSource(string path) => _movedSource = path;
    public void SuppressCleanup() => _cleanup = false;

    public async Task DisposeProviderAsync()
    {
        if (_provider is null) return;
        await _provider.DisposeAsync();
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(Root, "PersonalDAM", "Database", "PersonalDAM.db"),
            ForeignKeys = true
        }.ConnectionString);
        SqliteConnection.ClearPool(connection);
        _provider = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeProviderAsync();
        if (!_cleanup) return;
        var runsRoot = Path.Combine(FindRepositoryRoot(), "TestResults", "Runs");
        var target = Path.GetFullPath(Root);
        if (!target.StartsWith(Path.GetFullPath(runsRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Test cleanup target escaped TestResults/Runs.");
        if (_movedSource is not null && Directory.Exists(_movedSource)) Directory.Move(_movedSource, SourceRoot);
        if (Directory.Exists(target)) Directory.Delete(target, true);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PersonalDAM.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private sealed class FakeMetadataReader : IMediaMetadataReader
    {
        public Task<MediaMetadataSnapshot> ReadAsync(string path, MediaType mediaType, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long? duration = mediaType is MediaType.Audio or MediaType.Video ? 65_000L : null;
            return Task.FromResult(new MediaMetadataSnapshot(null, mediaType == MediaType.Audio ? null : 1600,
                mediaType == MediaType.Audio ? null : 900, duration, mediaType == MediaType.Video ? 30 : null,
                null, null, null, mediaType == MediaType.Audio ? Path.GetFileNameWithoutExtension(path) : null,
                mediaType == MediaType.Audio ? "Test Artist" : null, null, null, null, null));
        }
    }
}
