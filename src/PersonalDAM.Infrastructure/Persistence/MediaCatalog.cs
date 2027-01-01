using Microsoft.EntityFrameworkCore;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;

namespace PersonalDAM.Infrastructure.Persistence;

public sealed partial class MediaCatalog(IDbContextFactory<PersonalDamDbContext> factory, IThumbnailService thumbnailService, CatalogScanGate scanGate) : IMediaCatalog
{
    public async Task<IReadOnlyList<MediaSource>> GetSourcesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.ActiveSources.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }

    public async Task<MediaSource> AddSourceAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalized = NormalizeDirectory(path);
        if (!Directory.Exists(normalized)) throw new DirectoryNotFoundException(normalized);

        using var lease = await scanGate.EnterAsync(cancellationToken);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var existingPaths = await db.MediaSources.Select(x => x.RootPath).ToListAsync(cancellationToken);
        var existingSource = await db.MediaSources.SingleOrDefaultAsync(x => x.RootPath == normalized, cancellationToken);
        if (existingSource is not null)
        {
            var marker = await db.ApplicationSettings.FindAsync([DetachedKey(existingSource.Id)], cancellationToken);
            if (marker is not null)
            {
                db.ApplicationSettings.Remove(marker);
                await db.SaveChangesAsync(cancellationToken);
                return existingSource;
            }
        }
        if (existingPaths.Any(existing => PathsOverlap(existing, normalized)))
            throw new InvalidOperationException("Seçilen klasör mevcut bir medya kaynağıyla çakışıyor.");

        var source = new MediaSource
        {
            Name = new DirectoryInfo(normalized).Name is { Length: > 0 } name ? name : normalized,
            RootPath = normalized,
            IsAvailable = true,
            IsAutomaticScanEnabled = true
        };
        db.MediaSources.Add(source);
        await db.SaveChangesAsync(cancellationToken);
        return source;
    }

    public async Task RemoveSourceAsync(long sourceId, CancellationToken cancellationToken = default)
    {
        using var lease = await scanGate.EnterAsync(cancellationToken);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (!await db.ActiveSources.AnyAsync(source => source.Id == sourceId, cancellationToken)) return;
        // Keep catalog identities and user annotations when the same root is added again.
        db.ApplicationSettings.Add(new ApplicationSetting { Key = DetachedKey(sourceId), Value = "true", UpdatedUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string DetachedKey(long sourceId) => PersonalDamDbContext.DetachedSourcePrefix + sourceId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public async Task<IReadOnlyList<MediaAsset>> QueryAssetsAsync(MediaQuery query, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await OrderAssets(db, query).Include(x => x.MusicDetails)
            .Skip(Math.Max(0, query.Skip)).Take(Math.Clamp(query.Take, 1, 2000)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<long>> QueryAudioQueueAsync(MediaQuery query, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await OrderAssets(db, query with { MediaType = MediaType.Audio })
            .Select(asset => asset.Id).ToListAsync(cancellationToken);
    }

    private static IOrderedQueryable<MediaAsset> OrderAssets(PersonalDamDbContext db, MediaQuery query)
    {
        var assets = db.ActiveAssets.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            var term = query.SearchText.Trim();
            var pattern = LiteralLikePattern(term);
            var isNumber = int.TryParse(term, out var numeric);
            var isYear = isNumber && numeric is >= 1800 and <= 2200;
            var isMonth = isNumber && numeric is >= 1 and <= 12;
            assets = assets.Where(x =>
                (isYear && (x.EffectiveYear == numeric || x.FolderYear == numeric)) ||
                (isMonth && (x.EffectiveMonth == numeric || x.FolderMonth == numeric)) ||
                EF.Functions.Like(x.FileName, pattern, "\\") ||
                (x.Description != null && EF.Functions.Like(x.Description, pattern, "\\")) ||
                (x.CameraModel != null && EF.Functions.Like(x.CameraModel, pattern, "\\")) ||
                (x.MediaFolder != null && EF.Functions.Like(x.MediaFolder.Name, pattern, "\\")) ||
                (x.MusicDetails != null && ((x.MusicDetails.Title != null && EF.Functions.Like(x.MusicDetails.Title, pattern, "\\")) ||
                    (x.MusicDetails.Artist != null && EF.Functions.Like(x.MusicDetails.Artist, pattern, "\\")))) ||
                x.MediaTags.Any(mt => EF.Functions.Like(mt.Tag!.Name, pattern, "\\")));
        }
        if (query.MediaType is { } mediaType) assets = assets.Where(x => x.MediaType == mediaType);
        if (query.SourceId is { } sourceId) assets = assets.Where(x => x.MediaSourceId == sourceId);
        if (query.FolderPath is { } folder)
        {
            var prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
            assets = assets.Where(x => x.FilePath.StartsWith(prefix));
        }
        if (query.HasCoordinates) assets = assets.Where(x => x.Latitude >= -90 && x.Latitude <= 90 && x.Longitude >= -180 && x.Longitude <= 180);
        if (query.PlaylistId is { } playlistId)
            assets = assets.Where(x => db.PlaylistItems.Any(item => item.PlaylistId == playlistId && item.MediaAssetId == x.Id));
        if (query.Artist is { } artist) assets = assets.Where(x => x.MusicDetails!.Artist == artist);
        if (query.MusicAlbum is { } musicAlbum) assets = assets.Where(x => x.MusicDetails!.Album == musicAlbum);
        if (query.FromUtc is { } from) assets = assets.Where(x => x.EffectiveDateUtc >= from);
        if (query.ToUtc is { } to) assets = assets.Where(x => x.EffectiveDateUtc <= to);
        if (query.MinimumFileSize is { } minSize) assets = assets.Where(x => x.FileSize >= minSize);
        if (query.MaximumDurationMilliseconds is { } maxDuration) assets = assets.Where(x => x.DurationMilliseconds <= maxDuration);
        if (query.MinimumWidth is { } minWidth) assets = assets.Where(x => x.Width >= minWidth);
        if (!string.IsNullOrWhiteSpace(query.Camera))
        {
            var cameraPattern = LiteralLikePattern(query.Camera.Trim());
            assets = assets.Where(x => x.CameraModel != null && EF.Functions.Like(x.CameraModel, cameraPattern, "\\"));
        }
        if (string.Equals(query.Orientation, "landscape", StringComparison.OrdinalIgnoreCase)) assets = assets.Where(x => x.Width > x.Height);
        if (string.Equals(query.Orientation, "portrait", StringComparison.OrdinalIgnoreCase)) assets = assets.Where(x => x.Height > x.Width);

        var sorted = (query.SortBy.ToLowerInvariant(), query.Descending) switch
        {
            ("playlist", _) when query.PlaylistId is { } playlist => assets.OrderBy(x => db.PlaylistItems
                .Where(item => item.PlaylistId == playlist && item.MediaAssetId == x.Id).Select(item => item.SortOrder).FirstOrDefault()),
            ("name", false) => assets.OrderBy(x => x.FileName),
            ("name", true) => assets.OrderByDescending(x => x.FileName),
            ("size", false) => assets.OrderBy(x => x.FileSize),
            ("size", true) => assets.OrderByDescending(x => x.FileSize),
            ("duration", false) => assets.OrderBy(x => x.DurationMilliseconds),
            ("duration", true) => assets.OrderByDescending(x => x.DurationMilliseconds),
            (_, false) => assets.OrderBy(x => x.EffectiveDateUtc),
            _ => assets.OrderByDescending(x => x.EffectiveDateUtc)
        };
        return sorted.ThenBy(x => x.Id);
    }

    public async Task<MediaAsset?> FindAssetAsync(long assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.ActiveAssets.AsNoTracking().Include(x => x.MusicDetails).Include(x => x.MediaTags).ThenInclude(x => x.Tag)
            .FirstOrDefaultAsync(x => x.Id == assetId, cancellationToken);
    }

    public async Task SetThumbnailPathAsync(long assetId, string? thumbnailPath, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.ActiveAssets.Where(x => x.Id == assetId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ThumbnailPath, thumbnailPath), cancellationToken);
    }

    public async Task UpdateDescriptionAsync(IReadOnlyCollection<long> assetIds, string? description, CancellationToken cancellationToken = default)
    {
        if (assetIds.Count == 0) return;
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.MediaAssets.Where(x => assetIds.Contains(x.Id)).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Description, description), cancellationToken);
    }

    public async Task UpdateDateOverrideAsync(long assetId, PartialMediaDate? mediaDate, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var asset = await db.MediaAssets.FindAsync([assetId], cancellationToken) ?? throw new InvalidOperationException("Medya bulunamadı.");
        asset.UserDateOverrideUtc = mediaDate?.Instant;
        asset.UserDateOverrideYear = mediaDate?.Year;
        asset.UserDateOverrideMonth = mediaDate?.Month;
        asset.UserDateOverridePrecision = mediaDate?.Precision ?? DatePrecision.Unknown;
        var folder = new PartialMediaDate(null, asset.FolderYear, asset.FolderMonth,
            asset.FolderMonth is not null ? DatePrecision.Month : asset.FolderYear is not null ? DatePrecision.Year : DatePrecision.Unknown, "folder");
        var resolved = MediaDateResolver.Resolve(mediaDate, asset.CaptureDateUtc, asset.MetadataDateUtc, folder, asset.FileCreatedUtc, asset.FileModifiedUtc);
        asset.EffectiveDatePrecision = resolved.Precision;
        asset.EffectiveDateUtc = MediaDateResolver.ToSortableInstant(resolved);
        asset.EffectiveYear = resolved.Year;
        asset.EffectiveMonth = resolved.Month;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddTagsAsync(IReadOnlyCollection<long> assetIds, IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default)
    {
        var normalized = tags.Select(x => x.Trim()).Where(x => x.Length is > 0 and <= 100).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (assetIds.Count == 0 || normalized.Length == 0) return;
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tagEntities = new List<Tag>();
        foreach (var name in normalized)
        {
            var tag = await db.Tags.FirstOrDefaultAsync(x => x.Name == name, cancellationToken);
            if (tag is null) { tag = new Tag { Name = name }; db.Tags.Add(tag); await db.SaveChangesAsync(cancellationToken); }
            tagEntities.Add(tag);
        }
        var existing = await db.MediaTags.Where(x => assetIds.Contains(x.MediaAssetId) && tagEntities.Select(t => t.Id).Contains(x.TagId))
            .Select(x => new { x.MediaAssetId, x.TagId }).ToListAsync(cancellationToken);
        foreach (var assetId in assetIds)
        foreach (var tag in tagEntities)
            if (!existing.Any(x => x.MediaAssetId == assetId && x.TagId == tag.Id)) db.MediaTags.Add(new MediaTag { MediaAssetId = assetId, TagId = tag.Id });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<long> GetPlaybackPositionAsync(long assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.PlaybackHistory.AsNoTracking().Where(x => x.MediaAssetId == assetId)
            .Select(x => (long?)x.PositionMilliseconds).FirstOrDefaultAsync(cancellationToken) ?? 0;
    }

    public async Task SavePlaybackPositionAsync(long assetId, long positionMilliseconds, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var history = await db.PlaybackHistory.FirstOrDefaultAsync(x => x.MediaAssetId == assetId, cancellationToken);
        if (history is null) db.PlaybackHistory.Add(new PlaybackHistory { MediaAssetId = assetId, PositionMilliseconds = Math.Max(0, positionMilliseconds), LastPlayedUtc = DateTimeOffset.UtcNow });
        else { history.PositionMilliseconds = Math.Max(0, positionMilliseconds); history.LastPlayedUtc = DateTimeOffset.UtcNow; }
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<LibraryStatistics> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var assetCount = await db.ActiveAssets.LongCountAsync(cancellationToken);
        var photoCount = await db.ActiveAssets.LongCountAsync(x => x.MediaType == MediaType.Photo, cancellationToken);
        var videoCount = await db.ActiveAssets.LongCountAsync(x => x.MediaType == MediaType.Video, cancellationToken);
        var audioCount = await db.ActiveAssets.LongCountAsync(x => x.MediaType == MediaType.Audio, cancellationToken);
        var totalBytes = await db.ActiveAssets.Select(x => (long?)x.FileSize).SumAsync(cancellationToken) ?? 0;
        var thumbnailBytes = await thumbnailService.GetCacheSizeAsync(cancellationToken);
        return new LibraryStatistics(assetCount, photoCount, videoCount, audioCount, totalBytes, thumbnailBytes);
    }

    public async Task<IReadOnlyList<SourceTreeNode>> GetSourceTreeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var sources = await db.ActiveSources.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var folders = await db.MediaFolders.AsNoTracking().Where(folder => db.ActiveSources.Any(source => source.Id == folder.MediaSourceId))
            .OrderBy(x => x.FullPath).ToListAsync(cancellationToken);
        return sources.Select(source => new SourceTreeNode(source.Id, source.Name, source.RootPath, source.IsAvailable,
            BuildChildren(folders.Where(x => x.MediaSourceId == source.Id).ToLookup(x => x.ParentId), null)
                .Where(folder => !string.Equals(folder.FullPath, source.RootPath, StringComparison.OrdinalIgnoreCase)).ToArray())).ToArray();
    }

    private static FolderTreeNode[] BuildChildren(ILookup<long?, MediaFolder> folders, long? parentId) =>
        folders[parentId].Select(x => new FolderTreeNode(x.Name, x.FullPath, BuildChildren(folders, x.Id))).ToArray();

    private static string ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var normalized = name.Trim();
        if (normalized.Length > 200) throw new ArgumentOutOfRangeException(nameof(name));
        return normalized;
    }

    private static string NormalizeDirectory(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static bool PathsOverlap(string first, string second)
    {
        var a = NormalizeDirectory(first);
        var b = NormalizeDirectory(second);
        return ArchivePath.IsWithinOrEqual(a, b) || ArchivePath.IsWithinOrEqual(b, a);
    }

    private static string LiteralLikePattern(string term) =>
        "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";
}
