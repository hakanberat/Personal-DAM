using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalDAM.Core.Models;
using PersonalDAM.Infrastructure.Scanning;

namespace PersonalDAM.Tests;

public sealed class MediaWatcherLifecycleTests
{
    [Fact]
    public async Task RemovingAndReaddingSourceDisposesItsWatcherAndPreservesOthers()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var first = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        var secondPath = Directory.CreateDirectory(Path.Combine(environment.Root, "Second")).FullName;
        var second = await environment.Catalog.AddSourceAsync(secondPath);
        await using var watcher = new MediaWatcherService(environment.Catalog, environment.Scanner, NullLogger<MediaWatcherService>.Instance);
        await Task.WhenAll(watcher.StartAsync(), watcher.StartAsync());
        await watcher.RefreshAsync();
        var removed = Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(first.Id));
        var retained = Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(second.Id));

        await environment.Catalog.RemoveSourceAsync(first.Id);
        await watcher.RefreshAsync();
        Assert.Null(await watcher.GetWatcherAsync(first.Id));
        Assert.False(removed.EnableRaisingEvents);
        Assert.Same(retained, await watcher.GetWatcherAsync(second.Id));

        var readded = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await watcher.RefreshAsync();
        Assert.Equal(first.Id, readded.Id);
        Assert.NotSame(removed, Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(first.Id)));
        Assert.Same(retained, await watcher.GetWatcherAsync(second.Id));

        await watcher.StopAsync();
        Assert.False(retained.EnableRaisingEvents);
        Assert.Null(await watcher.GetWatcherAsync(second.Id));
        await watcher.StartAsync();
        await watcher.RefreshAsync();
        Assert.NotNull(await watcher.GetWatcherAsync(second.Id));
        await watcher.DisposeAsync();
        await watcher.StartAsync();
        await watcher.RefreshAsync();
        Assert.Null(await watcher.GetWatcherAsync(second.Id));
    }

    [Fact]
    public async Task ADisconnectedSourceRelocatesAndWatchesOnlyTheNewPath()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await using var watcher = new MediaWatcherService(environment.Catalog, environment.Scanner, NullLogger<MediaWatcherService>.Instance);
        await watcher.StartAsync();
        await watcher.RefreshAsync();
        var original = Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(source.Id));
        var moved = Path.Combine(environment.Root, "Relocated");
        Directory.Move(environment.SourceRoot, moved);
        environment.TrackMovedSource(moved);

        await WaitUntilAsync(async () => !(await environment.Catalog.GetSourcesAsync()).Single().IsAvailable &&
            await watcher.GetWatcherAsync(source.Id) is null);
        Assert.Null(await watcher.GetWatcherAsync(source.Id));
        Assert.False(original.EnableRaisingEvents);
        await environment.Catalog.RelocateSourceAsync(source.Id, moved);
        await watcher.RefreshAsync();
        var relocated = Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(source.Id));
        Assert.Equal(moved, relocated.Path);

        var fixture = Path.Combine(moved, "new.wav");
        await File.WriteAllBytesAsync(fixture, [1, 2, 3]);
        await WaitUntilAsync(async () => (await environment.Catalog.QueryAssetsAsync(new MediaQuery())).Count == 1);
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(fixture));
    }

    [Fact]
    public async Task PerSourceAutomaticScanSettingDisposesAndRestoresWatcher()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await using var watcher = new MediaWatcherService(environment.Catalog, environment.Scanner, NullLogger<MediaWatcherService>.Instance);
        await watcher.StartAsync();
        await watcher.RefreshAsync();
        var enabled = Assert.IsType<FileSystemWatcher>(await watcher.GetWatcherAsync(source.Id));

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(environment.Root, "PersonalDAM", "Database", "PersonalDAM.db"),
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ConnectionString;
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE MediaSources SET IsAutomaticScanEnabled = $enabled WHERE Id = $id";
        command.Parameters.AddWithValue("$id", source.Id);
        var flag = command.Parameters.AddWithValue("$enabled", false);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        await WaitUntilAsync(async () => await watcher.GetWatcherAsync(source.Id) is null);
        Assert.False(enabled.EnableRaisingEvents);

        flag.Value = true;
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        await WaitUntilAsync(async () => await watcher.GetWatcherAsync(source.Id) is not null);
        Assert.NotSame(enabled, await watcher.GetWatcherAsync(source.Id));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        while (!await condition()) await Task.Delay(100, timeout.Token);
    }
}
