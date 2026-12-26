using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;

namespace PersonalDAM.Tests;

public sealed class MusicPlaybackQueueTests
{
    [Fact]
    public async Task RecursiveQueueAppliesGalleryQueryAcrossPagesAndBeyondTwoThousandTracks()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var archive = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "Archive")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(archive, "Albums", "Deep")).FullName;
        const int tracks = 2105, pageSize = 120;
        for (var index = 0; index < tracks; index++)
            await File.WriteAllBytesAsync(Path.Combine(nested, $"track-{index:D4}.wav"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(archive, "track-photo.jpg"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(archive, "excluded.wav"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "track-outside.wav"), [1, 2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);

        var query = new MediaQuery(SearchText: "track", MediaType: MediaType.Audio, SourceId: source.Id,
            FolderPath: archive, Artist: "Test Artist", MinimumFileSize: 2, SortBy: "name", Descending: true, Take: pageSize);
        var firstPage = await environment.Catalog.QueryAssetsAsync(query);
        var secondPage = await environment.Catalog.QueryAssetsAsync(query with { Skip = pageSize });
        var lastPage = await environment.Catalog.QueryAssetsAsync(query with { Skip = 2000 });
        var ids = await environment.Catalog.QueryAudioQueueAsync(query with { Skip = pageSize });
        var queue = new MusicPlaybackOrder(ids);

        Assert.Equal(tracks, queue.Count);
        Assert.Equal(tracks, ids.Distinct().Count());
        Assert.Equal(firstPage.Select(asset => asset.Id), ids.Take(pageSize));
        Assert.Equal(lastPage.Select(asset => asset.Id), ids.Skip(2000));
        Assert.Equal("track-2104.wav", firstPage[0].FileName);
        Assert.True(queue.Select(firstPage[^1].Id));
        Assert.Equal(secondPage[0].Id, queue.Move(1, wrap: false));
        Assert.Equal(firstPage[^1].Id, queue.Move(-1, wrap: false));
        Assert.True(queue.Select(ids[2000]));
        Assert.Equal(ids[2001], queue.Move(1, wrap: false));
        Assert.True(queue.Select(ids[^1]));
        Assert.Null(queue.Move(1, wrap: false));
        Assert.Equal(ids[0], queue.Move(1, wrap: true));
    }

    [Fact]
    public async Task PlaylistQueueUsesInsertionOrderAndIgnoresDuplicateSelections()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        foreach (var name in new[] { "a.wav", "b.wav", "c.wav" })
            await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, name), [1]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var assets = await environment.Catalog.QueryAssetsAsync(new MediaQuery(SortBy: "name", Descending: false));
        var playlist = await environment.Catalog.CreatePlaylistAsync("Playback order");
        long[] selection = [assets[2].Id, assets[0].Id, assets[2].Id, assets[1].Id];
        await environment.Catalog.UpdatePlaylistItemsAsync(playlist, selection, true);

        var queue = await environment.Catalog.QueryAudioQueueAsync(new MediaQuery(PlaylistId: playlist, SortBy: "playlist", Take: 1));
        Assert.Equal(selection.Distinct(), queue);
    }

    [Fact]
    public void ShuffleVisitsEveryTrackOnceAndPreviousReturnsThePlayedTrack()
    {
        var queue = new MusicPlaybackOrder([1, 2, 2, 3, 4]);
        Assert.True(queue.Select(3));
        queue.SetShuffle(true);
        Assert.Equal(3, queue.Current);
        var second = queue.Move(1, wrap: false);
        Assert.NotEqual(3, second);
        Assert.Equal(3, queue.Move(-1, wrap: false));
        Assert.Equal(second, queue.Move(1, wrap: false));
        var third = queue.Move(1, wrap: false);
        var last = queue.Move(1, wrap: false);
        Assert.Equal(4, new long?[] { 3, second, third, last }.Distinct().Count());
        Assert.Null(queue.Move(1, wrap: false));
        Assert.Equal(3, queue.Move(1, wrap: true));
        queue.SetShuffle(false);
        Assert.Equal(4, queue.Move(1, wrap: false));
    }
}
