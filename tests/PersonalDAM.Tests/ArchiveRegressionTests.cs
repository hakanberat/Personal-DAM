using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;

namespace PersonalDAM.Tests;

public sealed class ArchiveRegressionTests
{
    [Fact]
    public async Task NumericDeepAndEmptyFoldersExposePhysicalNamesAndRecursiveMixedMedia()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var october = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "2026", "10")).FullName;
        var child = Directory.CreateDirectory(Path.Combine(october, "Kişisel", "A", "B", "Boş")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(october, "photo.jpg"), [1]);
        await File.WriteAllBytesAsync(Path.Combine(october, "music.mp3"), [2]);
        await File.WriteAllBytesAsync(Path.Combine(child, "video.mp4"), [3]);
        var empty = Directory.CreateDirectory(Path.Combine(child, "01")).FullName;
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);

        var year = Assert.Single(Assert.Single(await environment.Catalog.GetSourceTreeAsync()).Folders);
        Assert.Equal("2026", year.Name);
        var month = Assert.Single(year.Children);
        Assert.Equal("10", month.Name);
        Assert.Equal(october, month.FullPath);
        var end = Assert.Single(Assert.Single(Assert.Single(Assert.Single(Assert.Single(month.Children).Children).Children).Children).Children);
        Assert.Equal("01", end.Name);
        var items = await environment.Catalog.QueryAssetsAsync(new MediaQuery(SourceId: source.Id, FolderPath: october));
        Assert.Equal(3, items.Count);
        Assert.Contains(items, asset => asset.MediaType == MediaType.Audio);
        Assert.Contains(items, asset => asset.MediaType == MediaType.Photo);
        Assert.Contains(items, asset => asset.MediaType == MediaType.Video);
        Assert.Empty(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: empty)));
        Assert.Equal("video.mp4", Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: child))).FileName);
    }

    [Fact]
    public async Task RecursiveBrowseFiltersSortsAndPagesTheCatalogWithoutRepeatingAssets()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var parent = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "Foto%_A")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(parent, "Negatifler")).FullName;
        var deep = nested;
        for (var level = 0; level < 30; level++) deep = Path.Combine(deep, "d");
        Directory.CreateDirectory(deep);

        var prefixSibling = Directory.CreateDirectory(parent + "-old").FullName;
        var wildcardSibling = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "FotoXXA")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(prefixSibling, "match.jpg"), [1]);
        await File.WriteAllBytesAsync(Path.Combine(wildcardSibling, "match.jpg"), [1]);
        await File.WriteAllBytesAsync(Path.Combine(parent, "match.jpg"), [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(nested, "match.jpg"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(deep, "match.jpg"), [3, 4]);
        await File.WriteAllBytesAsync(Path.Combine(deep, "other.jpg"), [1]);
        await File.WriteAllBytesAsync(Path.Combine(deep, "match.mp4"), [1]);

        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        await File.WriteAllBytesAsync(Path.Combine(nested, "match-unindexed.jpg"), [1]);

        var query = new MediaQuery(SearchText: "match", MediaType: MediaType.Photo, SourceId: source.Id,
            FolderPath: parent + Path.DirectorySeparatorChar, SortBy: "size", Descending: false, Take: 2);
        var firstPage = await environment.Catalog.QueryAssetsAsync(query);
        var secondPage = await environment.Catalog.QueryAssetsAsync(query with { Skip = 2 });
        var lastPage = await environment.Catalog.QueryAssetsAsync(query with { Skip = 4 });
        var combined = firstPage.Concat(secondPage).ToArray();

        Assert.Equal(2, firstPage.Count);
        Assert.Single(secondPage);
        Assert.Empty(lastPage);
        Assert.Equal(3, combined.Select(asset => asset.Id).Distinct().Count());
        Assert.Equal([2L, 2L, 3L], combined.Select(asset => asset.FileSize));
        var expectedPaths = new[] { Path.Combine(nested, "match.jpg"), Path.Combine(deep, "match.jpg"), Path.Combine(parent, "match.jpg") };
        Assert.Equal(expectedPaths.Order(StringComparer.Ordinal), combined.Select(asset => asset.FilePath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RapidSwitchesRejectStaleGalleryAndThumbnailResults()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var first = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "A")).FullName;
        var last = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "B")).FullName;
        var firstChild = Directory.CreateDirectory(Path.Combine(first, "Child")).FullName;
        var lastChild = Directory.CreateDirectory(Path.Combine(last, "Child", "Deep")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(firstChild, "old.jpg"), [1]);
        await File.WriteAllBytesAsync(Path.Combine(lastChild, "new.jpg"), [2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);

        using var requests = new LatestGalleryRequest();
        var old = requests.Replace();
        var oldItems = await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: first), old);
        var finishThumbnail = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lateThumbnail = TryApplyThumbnailAsync();
        for (var index = 0; index < 30; index++) requests.Replace();
        var current = requests.Token;
        var newItems = await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: last), current);
        finishThumbnail.SetResult();

        Assert.True(old.IsCancellationRequested);
        Assert.False(requests.IsCurrent(old));
        Assert.Equal("old.jpg", Assert.Single(oldItems).FileName);
        Assert.False(await lateThumbnail);
        Assert.True(requests.IsCurrent(current));
        Assert.Equal("new.jpg", Assert.Single(newItems).FileName);
        requests.Cancel();
        Assert.False(requests.IsCurrent(current));

        async Task<bool> TryApplyThumbnailAsync()
        {
            await finishThumbnail.Task;
            return requests.IsCurrent(old);
        }
    }

    [Fact]
    public async Task RemovalAndReadditionPreserveMusicNotesTagsPlaylistsAndFiles()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var media = Path.Combine(environment.SourceRoot, "song.mp3");
        var bytes = new byte[] { 1, 2, 3 };
        await File.WriteAllBytesAsync(media, bytes);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        var other = await environment.Catalog.AddSourceAsync(Directory.CreateDirectory(Path.Combine(environment.Root, "Other")).FullName);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var asset = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SourceId: source.Id)));
        await environment.Catalog.UpdateDescriptionAsync([asset.Id], "Keep");
        await environment.Catalog.AddTagsAsync([asset.Id], ["SavedTag"]);
        await environment.Catalog.UpdateMusicNotesAsync(asset.Id, new MusicNotes("Prompt", null, null, null, null, null, null, true));
        var playlist = await environment.Catalog.CreatePlaylistAsync("Saved");
        await environment.Catalog.UpdatePlaylistItemsAsync(playlist, [asset.Id], true);

        await environment.Catalog.RemoveSourceAsync(other.Id);
        Assert.Equal(asset.Id, Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SourceId: source.Id))).Id);
        await environment.Catalog.RemoveSourceAsync(source.Id);
        Assert.Empty(await environment.Catalog.GetSourcesAsync());
        Assert.Empty(await environment.Catalog.GetSourceTreeAsync());
        Assert.Empty(await environment.Catalog.QueryAssetsAsync(new MediaQuery(PlaylistId: playlist)));
        Assert.Equal(0L, (await environment.Catalog.GetStatisticsAsync()).AssetCount);
        Assert.Equal(0, Assert.Single(await environment.Catalog.GetPlaylistsAsync()).Count);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(media));

        var restored = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        Assert.Equal(source.Id, restored.Id);
        await environment.Scanner.ScanSourceAsync(restored.Id);
        var visible = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(PlaylistId: playlist)));
        var details = await environment.Catalog.FindAssetAsync(visible.Id);
        Assert.NotNull(details);
        Assert.Equal(asset.Id, details.Id);
        Assert.Equal("Keep", details.Description);
        Assert.Equal("SavedTag", Assert.Single(details.MediaTags).Tag?.Name);
        Assert.Equal("Prompt", details.MusicDetails?.AiPrompt);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(media));
    }

    [Fact]
    public async Task SwitchingAndRemovingWhileScanIsInFlightUsesOneCatalogBoundary()
    {
        var reader = new ControlledReader();
        await using var environment = await TestEnvironment.CreateAsync(reader: reader);
        var other = Directory.CreateDirectory(Path.Combine(environment.Root, "Other")).FullName;
        var otherId = (await environment.Catalog.AddSourceAsync(other)).Id;
        await File.WriteAllBytesAsync(Path.Combine(other, "keep.jpg"), [1]);
        await environment.Scanner.ScanSourceAsync(otherId);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        var file = Path.Combine(environment.SourceRoot, "wait.jpg");
        await File.WriteAllBytesAsync(file, [2]);
        var scan = environment.Scanner.ScanSourceAsync(source.Id);
        try
        {
            await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Empty(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: environment.SourceRoot)));
            Assert.Equal("keep.jpg", Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: other))).FileName);
            var removal = environment.Catalog.RemoveSourceAsync(source.Id);
            Assert.False(removal.IsCompleted);
            reader.Release.TrySetResult();
            await Task.WhenAll(scan, removal).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(otherId, Assert.Single(await environment.Catalog.GetSourcesAsync()).Id);
            Assert.Empty(await environment.Catalog.QueryAssetsAsync(new MediaQuery(SourceId: source.Id)));
            Assert.Equal(0, (await environment.Scanner.ScanSourceAsync(source.Id)).Added);
            Assert.Equal(new byte[] { 2 }, await File.ReadAllBytesAsync(file));
        }
        finally
        {
            reader.Release.TrySetResult();
            await scan;
        }
    }

    private sealed class ControlledReader : IMediaMetadataReader
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<MediaMetadataSnapshot> ReadAsync(string path, MediaType mediaType, CancellationToken cancellationToken = default)
        {
            if (Path.GetFileName(path) == "wait.jpg")
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return new(null, 640, 480, null, null, null, null, null, null, null, null, null, null, null);
        }
    }
}
