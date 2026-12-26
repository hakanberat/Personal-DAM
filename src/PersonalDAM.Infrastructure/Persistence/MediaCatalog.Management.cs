using Microsoft.EntityFrameworkCore;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Infrastructure.Persistence;

public sealed partial class MediaCatalog
{
    public async Task RelocateSourceAsync(long sourceId, string rootPath, CancellationToken cancellationToken = default)
    {
        var target = NormalizeDirectory(rootPath);
        if (!Directory.Exists(target)) throw new DirectoryNotFoundException(target);
        using var lease = await scanGate.EnterAsync(cancellationToken);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var source = await db.ActiveSources.SingleOrDefaultAsync(source => source.Id == sourceId, cancellationToken) ?? throw new InvalidOperationException();
        if (source.IsAvailable && Directory.Exists(source.RootPath)) throw new InvalidOperationException("Yalnızca bağlantısı kesilmiş kaynaklar taşınabilir.");
        var otherRoots = await db.MediaSources.Where(x => x.Id != sourceId).Select(x => x.RootPath).ToListAsync(cancellationToken);
        if (otherRoots.Any(x => PathsOverlap(x, target))) throw new InvalidOperationException("Klasör başka bir kaynakla çakışıyor.");
        var oldRoot = source.RootPath;
        var oldPrefix = Path.EndsInDirectorySeparator(oldRoot) ? oldRoot : oldRoot + Path.DirectorySeparatorChar;
        var newPrefix = Path.EndsInDirectorySeparator(target) ? target : target + Path.DirectorySeparatorChar;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE MediaAssets SET FilePath = {newPrefix} || substr(FilePath, length({oldPrefix}) + 1), Availability = {(int)MediaAvailability.SourceDisconnected}, ThumbnailPath = NULL WHERE MediaSourceId = {sourceId}", cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE MediaFolders SET FullPath = CASE WHEN FullPath = {oldRoot} THEN {target} ELSE {newPrefix} || substr(FullPath, length({oldPrefix}) + 1) END WHERE MediaSourceId = {sourceId}", cancellationToken);
        source.RootPath = target;
        source.Name = new DirectoryInfo(target).Name;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateMusicNotesAsync(long assetId, MusicNotes notes, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var details = await db.MusicDetails.FindAsync([assetId], cancellationToken) ?? throw new InvalidOperationException();
        details.AiPrompt = notes.Prompt;
        details.NegativePrompt = notes.NegativePrompt;
        details.Lyrics = notes.Lyrics;
        details.AiModel = notes.Model;
        details.VersionNumber = notes.Version;
        details.CreationNotes = notes.Notes;
        details.IsPublished = notes.IsPublished;
        details.Genre = notes.Genre;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlaylistSummary>> GetPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Playlists.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new PlaylistSummary(x.Id, x.Name, x.Items.Count(item => db.ActiveAssets.Any(asset => asset.Id == item.MediaAssetId)))).ToListAsync(cancellationToken);
    }

    public async Task<long> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var playlist = new Playlist { Name = ValidateName(name), CreatedUtc = DateTimeOffset.UtcNow };
        db.Playlists.Add(playlist);
        await db.SaveChangesAsync(cancellationToken);
        return playlist.Id;
    }

    public async Task DeletePlaylistAsync(long playlistId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.Playlists.Where(x => x.Id == playlistId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task UpdatePlaylistItemsAsync(long playlistId, IReadOnlyCollection<long> assetIds, bool add, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var items = db.PlaylistItems.Where(x => x.PlaylistId == playlistId);
        if (!add)
        {
            await items.Where(x => assetIds.Contains(x.MediaAssetId)).ExecuteDeleteAsync(cancellationToken);
            return;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var ids = await db.MediaAssets.Where(x => x.MediaType == MediaType.Audio && assetIds.Contains(x.Id))
            .Where(x => !items.Any(item => item.MediaAssetId == x.Id)).Select(x => x.Id).ToHashSetAsync(cancellationToken);
        var order = await items.MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? -1;
        foreach (var id in assetIds)
            if (ids.Remove(id))
                db.PlaylistItems.Add(new PlaylistItem { PlaylistId = playlistId, MediaAssetId = id, SortOrder = ++order });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
