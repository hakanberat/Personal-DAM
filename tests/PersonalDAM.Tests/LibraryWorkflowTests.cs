using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Tests;

public sealed class LibraryWorkflowTests
{
    [Fact]
    public async Task SearchTreatsSqlWildcardCharactersAsLiteralText()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        foreach (var name in new[] { "cat_1.jpg", "catA1.jpg", "50%.jpg", "501.jpg" })
            await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, name), [1]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        Assert.Equal("cat_1.jpg", Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SearchText: "cat_1"))).FileName);
        Assert.Equal("50%.jpg", Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SearchText: "50%"))).FileName);
    }

    [Fact]
    public async Task DotPrefixedChildIsNotASeparateSource()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var child = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "..archive", "2020", "03")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(child, "photo.jpg"), [1]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.Catalog.AddSourceAsync(child));
        await environment.Scanner.ScanSourceAsync(source.Id);
        var asset = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: child)));
        Assert.Equal(2020, asset.FolderYear);
        var folder = Assert.Single(Assert.Single(await environment.Catalog.GetSourceTreeAsync()).Folders);
        Assert.Equal("..archive", folder.Name);
        Assert.Equal("03", Assert.Single(Assert.Single(folder.Children).Children).Name);
    }

    [Fact]
    public async Task DateSearchAndFolderBrowsePreserveIndependentDates()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var march = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "2020", "03")).FullName;
        var june = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "2022", "06")).FullName;
        var file = Path.Combine(march, "photo.jpg");
        await File.WriteAllBytesAsync(file, [1]);
        await File.WriteAllBytesAsync(Path.Combine(june, "video.mp4"), [2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var sorted = await environment.Catalog.QueryAssetsAsync(new MediaQuery());
        Assert.Equal(["video.mp4", "photo.jpg"], sorted.Select(x => x.FileName));
        var id = sorted[1].Id;
        await environment.Catalog.UpdateDateOverrideAsync(id, new PartialMediaDate(null, 2024, 8, DatePrecision.Month, "user"));
        await File.WriteAllBytesAsync(file, [1, 2]);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var datedAsset = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SearchText: "2024",
            FromUtc: new DateTimeOffset(2024, 8, 1, 0, 0, 0, TimeSpan.Zero),
            ToUtc: new DateTimeOffset(2024, 9, 1, 0, 0, 0, TimeSpan.Zero))));
        Assert.Empty(await environment.Catalog.QueryAssetsAsync(new MediaQuery(
            FromUtc: new DateTimeOffset(2020, 3, 1, 0, 0, 0, TimeSpan.Zero),
            ToUtc: new DateTimeOffset(2020, 4, 1, 0, 0, 0, TimeSpan.Zero))));
        Assert.Equal(id, datedAsset.Id);
        Assert.Equal(DatePrecision.Month, datedAsset.EffectiveDatePrecision);
        Assert.Null(datedAsset.UserDateOverrideUtc);
        Assert.Equal(id, Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: march))).Id);
    }

    [Fact]
    public async Task PlaylistAndDuplicateDetectionPreserveOriginalFiles()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        foreach (var name in new[] { "one.mp3", "two.mp3", "photo.jpg" })
            await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, name), [1, 2, 3]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var items = await environment.Catalog.QueryAssetsAsync(new MediaQuery(SortBy: "name", Descending: false));
        var playlist = await environment.Catalog.CreatePlaylistAsync("Tracks");
        await environment.Catalog.UpdatePlaylistItemsAsync(playlist, items.Select(x => x.Id).ToArray(), true);
        var tracks = await environment.Catalog.QueryAssetsAsync(new MediaQuery(PlaylistId: playlist, SortBy: "playlist"));
        Assert.Equal(2, tracks.Count);
        Assert.All(tracks, x => Assert.Equal(MediaType.Audio, x.MediaType));
        Assert.Equal(3, Assert.Single(await environment.Duplicates.FindDuplicatesAsync()).Files.Count);
        await environment.Catalog.UpdatePlaylistItemsAsync(playlist, [tracks[0].Id], false);
        Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(PlaylistId: playlist)));
        Assert.Equal(3, Directory.GetFiles(environment.SourceRoot).Length);
    }

    [Fact]
    public async Task DatabaseBackupRestoresIsolatedCatalog()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await environment.Catalog.CreatePlaylistAsync("Before");
        var path = await environment.Backup.CreateBackupAsync(Path.Combine(environment.Root, "Backups"));
        await environment.Catalog.CreatePlaylistAsync("After");
        await environment.Backup.RestoreBackupAsync(path);
        Assert.Equal("Before", Assert.Single(await environment.Catalog.GetPlaylistsAsync()).Name);
    }

    [Fact]
    public async Task ReconciliationRestoresAvailabilityAfterDriveReconnects()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "photo.jpg"), [4, 5]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var original = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery()));
        var renamed = environment.SourceRoot + "-moved";
        Directory.Move(environment.SourceRoot, renamed);
        await environment.Scanner.ScanSourceAsync(source.Id);
        await environment.Catalog.RelocateSourceAsync(source.Id, renamed);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var current = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery()));
        Assert.Equal(original.Id, current.Id);
        Assert.Equal(MediaAvailability.Available, current.Availability);
        Assert.Equal(Path.Combine(renamed, "photo.jpg"), current.FilePath);
    }
}
