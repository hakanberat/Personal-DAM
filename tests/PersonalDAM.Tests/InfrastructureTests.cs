using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Infrastructure;

namespace PersonalDAM.Tests;

public sealed class InfrastructureTests
{
    [Fact]
    public async Task IncrementalScanDoesNotDuplicateAndDoesNotModifyOriginal()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var folder = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "2020", "03"));
        var file = Path.Combine(folder.FullName, "original.jpg");
        var original = Enumerable.Range(0, 128).Select(x => (byte)x).ToArray();
        await File.WriteAllBytesAsync(file, original);
        var originalWrite = File.GetLastWriteTimeUtc(file);

        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        var first = await environment.Scanner.ScanSourceAsync(source.Id);
        var second = await environment.Scanner.ScanSourceAsync(source.Id);
        var assets = await environment.Catalog.QueryAssetsAsync(new MediaQuery(Take: 10));

        Assert.Equal(1, first.Added);
        Assert.Equal(0, second.Added);
        Assert.Equal(1, second.Skipped);
        Assert.Single(assets);
        Assert.Equal(2020, assets[0].FolderYear);
        Assert.Equal(3, assets[0].FolderMonth);
        Assert.Equal(original, await File.ReadAllBytesAsync(file));
        Assert.Equal(originalWrite, File.GetLastWriteTimeUtc(file));
    }

    [Fact]
    public async Task MissingSourceIsMarkedDisconnectedWithoutDeletingCatalogEntry()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "video.mp4"), [7, 8, 9]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var disconnectedPath = environment.SourceRoot + "-disconnected";
        Directory.Move(environment.SourceRoot, disconnectedPath);

        var result = await environment.Scanner.ScanSourceAsync(source.Id);
        var sources = await environment.Catalog.GetSourcesAsync();
        var assets = await environment.Catalog.QueryAssetsAsync(new MediaQuery(Take: 10));

        Assert.Equal(1, result.Errors);
        Assert.False(Assert.Single(sources).IsAvailable);
        Assert.Equal(MediaAvailability.SourceDisconnected, Assert.Single(assets).Availability);
        environment.TrackMovedSource(disconnectedPath);
    }

    [Fact]
    public async Task SqliteCatalogSurvivesServiceProviderRestart()
    {
        var environment = await TestEnvironment.CreateAsync();
        var root = environment.Root;
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "photo.png"), [10, 11, 12]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        await environment.DisposeProviderAsync();

        await using var reopened = await TestEnvironment.ReopenAsync(root, environment.SourceRoot);
        Assert.Single(await reopened.Catalog.QueryAssetsAsync(new MediaQuery(Take: 10)));
        environment.SuppressCleanup();
    }
}
