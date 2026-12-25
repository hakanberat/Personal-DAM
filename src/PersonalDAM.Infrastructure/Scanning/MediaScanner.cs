using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;
using PersonalDAM.Infrastructure.Persistence;
using PersonalDAM.Infrastructure.Storage;

namespace PersonalDAM.Infrastructure.Scanning;

public sealed class MediaScanner(
    IDbContextFactory<PersonalDamDbContext> factory,
    IMediaMetadataReader metadataReader,
    AppPaths appPaths,
    CatalogScanGate scanGate,
    ILogger<MediaScanner> logger) : IMediaScanner
{
    private const int BatchSize = 100;
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;
    private static readonly Action<ILogger, long, Exception?> ScanFailed = LoggerMessage.Define<long>(LogLevel.Error, new EventId(1001, nameof(ScanFailed)), "Media scan failed for source {SourceId}");
    private static readonly Action<ILogger, Exception?> FileSkipped = LoggerMessage.Define(LogLevel.Warning, new EventId(1002, nameof(FileSkipped)), "Skipping unreadable media file");
    private static readonly Action<ILogger, Exception?> DirectorySkipped = LoggerMessage.Define(LogLevel.Warning, new EventId(1003, nameof(DirectorySkipped)), "Skipping inaccessible directory");

    public async Task<ScanResult> ScanAllAsync(IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var sourceIds = await db.ActiveSources.AsNoTracking().Select(x => x.Id).ToListAsync(cancellationToken);
        var total = new MutableResult();
        foreach (var sourceId in sourceIds)
        {
            var result = await ScanSourceAsync(sourceId, progress, cancellationToken);
            total.Add(result);
        }
        return total.ToResult(cancellationToken.IsCancellationRequested);
    }

    public async Task<ScanResult> ScanSourceAsync(long sourceId, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using var lease = await scanGate.EnterAsync(cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => ScanSourceCoreAsync(sourceId, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async Task<ScanResult> ScanSourceCoreAsync(long sourceId, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        MediaSource? source;
        await using (var readDb = await factory.CreateDbContextAsync(cancellationToken))
        {
            source = await readDb.ActiveSources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId, cancellationToken);
        }
        if (source is null) return new ScanResult(0, 0, 0, 0, 0, false);

        var started = DateTimeOffset.UtcNow;
        var result = new MutableResult();
        if (!Directory.Exists(source.RootPath))
        {
            await MarkDisconnectedAsync(sourceId, started, cancellationToken);
            return new ScanResult(0, 0, 0, 0, 1, false);
        }

        await MarkConnectedAsync(sourceId, cancellationToken);
        var existing = await LoadExistingIndexAsync(sourceId, cancellationToken);
        var seenIds = new ConcurrentDictionary<long, byte>();
        var fileChannel = Channel.CreateBounded<string>(new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.Wait, SingleWriter = true });
        var preparedChannel = Channel.CreateBounded<PreparedAsset>(new BoundedChannelOptions(128) { FullMode = BoundedChannelFullMode.Wait, SingleWriter = false });

        using var pipeline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        async Task RunStageAsync(Func<Task> run)
        {
            try { await run(); }
            catch { await pipeline.CancelAsync(); throw; }
        }
        var producer = RunStageAsync(async () =>
        {
            await ProducePathsAsync(source, fileChannel.Writer, result, progress, pipeline.Token);
            fileChannel.Writer.TryComplete();
        });
        var workers = Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount / 2, 2, 6))
            .Select(_ => RunStageAsync(() => PrepareAssetsAsync(source, existing, seenIds, fileChannel.Reader, preparedChannel.Writer, result, progress, pipeline.Token))).ToArray();
        var finishPreparing = RunStageAsync(async () =>
        {
            await Task.WhenAll(workers);
            preparedChannel.Writer.TryComplete();
        });
        var writer = RunStageAsync(() => WriteBatchesAsync(source, preparedChannel.Reader, result, progress, pipeline.Token));

        try
        {
            await Task.WhenAll(producer, finishPreparing, writer);
            if (!Directory.Exists(source.RootPath)) await MarkDisconnectedAsync(sourceId, started, cancellationToken);
            else
            {
                if (!result.IncompleteEnumeration)
                    await MarkMissingAsync(sourceId, existing.Values.Where(x => !seenIds.ContainsKey(x.Id)).Select(x => x.Id), cancellationToken);
                result.FolderTreeChanged = await SyncFoldersAsync(source, result, cancellationToken);
            }
            await CompleteScanAsync(sourceId, started, result, false, cancellationToken);
            progress?.Report(new ScanProgress(sourceId, source.RootPath, result.Discovered, result.Processed, result.Added, result.Updated, result.Errors, true));
            return result.ToResult(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            fileChannel.Writer.TryComplete();
            preparedChannel.Writer.TryComplete();
            await CompleteScanAsync(sourceId, started, result, true, CancellationToken.None);
            return result.ToResult(true);
        }
        catch (Exception ex)
        {
            fileChannel.Writer.TryComplete(ex);
            preparedChannel.Writer.TryComplete(ex);
            ScanFailed(logger, sourceId, ex);
            result.IncrementErrors();
            await CompleteScanAsync(sourceId, started, result, false, CancellationToken.None, ex.Message);
            throw;
        }
    }

    private async Task ProducePathsAsync(MediaSource source, ChannelWriter<string> writer, MutableResult result,
        IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (var path in EnumerateMediaFiles(source.RootPath, result, cancellationToken))
        {
            result.IncrementDiscovered();
            await writer.WriteAsync(path, cancellationToken);
            if (result.Discovered % 100 == 0) Report(source.Id, path, result, progress);
        }
    }

    private async Task PrepareAssetsAsync(MediaSource source, IReadOnlyDictionary<string, ExistingAsset> existing,
        ConcurrentDictionary<long, byte> seenIds, ChannelReader<string> reader, ChannelWriter<PreparedAsset> writer,
        MutableResult result, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        await foreach (var path in reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { result.IncrementSkipped(); continue; }
                var modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (existing.TryGetValue(path, out var known) && known.FileSize == info.Length && known.FileModifiedUtc == modified &&
                    known.Availability is MediaAvailability.Available or MediaAvailability.Unsupported)
                {
                    seenIds.TryAdd(known.Id, 0);
                    result.IncrementSkipped();
                    result.IncrementProcessed();
                    continue;
                }
                if (known is not null) seenIds.TryAdd(known.Id, 0);

                var mediaType = MediaClassifier.Classify(path);
                var metadata = await metadataReader.ReadAsync(path, mediaType, cancellationToken);
                var folderDate = FolderDateParser.Parse(path, source.RootPath);
                var created = new DateTimeOffset(info.CreationTimeUtc, TimeSpan.Zero);
                var resolved = MediaDateResolver.Resolve(null, metadata.CaptureDateUtc, metadata.MetadataDateUtc, folderDate, created, modified);
                await writer.WriteAsync(new PreparedAsset(path, info.Name, info.Extension, Path.GetDirectoryName(path)!, mediaType,
                    info.Length, created, modified, metadata, folderDate, resolved, null), cancellationToken);
                result.IncrementProcessed();
                Report(source.Id, path, result, progress);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                result.IncrementErrors();
                FileSkipped(logger, ex);
            }
        }
    }

    private async Task WriteBatchesAsync(MediaSource source, ChannelReader<PreparedAsset> reader, MutableResult result,
        IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        var batch = new List<PreparedAsset>(BatchSize);
        await foreach (var item in reader.ReadAllAsync(cancellationToken))
        {
            batch.Add(item);
            if (batch.Count < BatchSize) continue;
            await PersistBatchAsync(source, batch, result, cancellationToken);
            Report(source.Id, item.Path, result, progress);
            batch.Clear();
        }
        if (batch.Count > 0) await PersistBatchAsync(source, batch, result, cancellationToken);
    }

    private async Task PersistBatchAsync(MediaSource source, IReadOnlyCollection<PreparedAsset> batch, MutableResult result, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var paths = batch.Select(x => x.Path).ToArray();
        var existingAssets = await db.MediaAssets.Include(x => x.MusicDetails).Where(x => paths.Contains(x.FilePath))
            .ToDictionaryAsync(x => x.FilePath, PathComparer, cancellationToken);
        var newAssets = batch.Where(item => !existingAssets.ContainsKey(item.Path)).ToArray();
        if (newAssets.Length > 0)
        {
            await InsertNewAssetsAsync(db, source.Id, newAssets, cancellationToken);
            var insertedPaths = newAssets.Select(item => item.Path).ToArray();
            var inserted = await db.MediaAssets.Where(asset => insertedPaths.Contains(asset.FilePath)).ToListAsync(cancellationToken);
            foreach (var asset in inserted) existingAssets.Add(asset.FilePath, asset);
        }

        var folderCache = await db.MediaFolders.Where(x => x.MediaSourceId == source.Id).ToDictionaryAsync(x => x.FullPath, PathComparer, cancellationToken);
        foreach (var prepared in batch)
        {
            var folder = EnsureFolder(db, source, prepared.DirectoryPath, folderCache);
            ApplyScanValues(existingAssets[prepared.Path], folder, prepared);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        result.AddPersisted(newAssets.Length, batch.Count - newAssets.Length);
    }

    private static Task<int> InsertNewAssetsAsync(PersonalDamDbContext db, long sourceId, PreparedAsset[] items, CancellationToken token)
    {
        // The original schema has a required legacy column with no default. Only new rows
        // supply its neutral value. The active EF model and existing rows do not depend on it.
        var rows = JsonSerializer.Serialize(items.Select(item => new
        {
            item.Path, item.FileName, item.Extension, MediaType = (int)item.MediaType,
            item.FileSize, item.CreatedUtc, item.ModifiedUtc
        }));
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO MediaAssets
                (MediaSourceId, FilePath, FileName, Extension, MediaType, FileSize, FileCreatedUtc, FileModifiedUtc,
                 UserDateOverridePrecision, EffectiveDatePrecision, IsFavorite, Availability, LastIndexedUtc)
            SELECT {sourceId}, json_extract(value, '$.Path'), json_extract(value, '$.FileName'),
                json_extract(value, '$.Extension'), json_extract(value, '$.MediaType'), json_extract(value, '$.FileSize'),
                json_extract(value, '$.CreatedUtc'), json_extract(value, '$.ModifiedUtc'),
                {(int)DatePrecision.Unknown}, {(int)DatePrecision.Unknown}, 0, {(int)MediaAvailability.Available}, {DateTimeOffset.UtcNow}
            FROM json_each({rows})
            """, token);
    }

    private static void ApplyScanValues(MediaAsset asset, MediaFolder folder, PreparedAsset item)
    {
        asset.MediaFolder = folder;
        asset.FileName = item.FileName;
        asset.Extension = item.Extension;
        asset.MediaType = item.MediaType;
        asset.FileSize = item.FileSize;
        asset.FileCreatedUtc = item.CreatedUtc;
        asset.FileModifiedUtc = item.ModifiedUtc;
        asset.CaptureDateUtc = item.Metadata.CaptureDateUtc;
        asset.MetadataDateUtc = item.Metadata.MetadataDateUtc;
        asset.FolderYear = item.FolderDate.Year;
        asset.FolderMonth = item.FolderDate.Month;
        var effective = asset.UserDateOverridePrecision == DatePrecision.Unknown ? item.ResolvedDate :
            new PartialMediaDate(asset.UserDateOverrideUtc, asset.UserDateOverrideYear, asset.UserDateOverrideMonth, asset.UserDateOverridePrecision, "user");
        asset.EffectiveDatePrecision = effective.Precision;
        asset.EffectiveDateUtc = MediaDateResolver.ToSortableInstant(effective);
        asset.EffectiveYear = effective.Year;
        asset.EffectiveMonth = effective.Month;
        asset.ContentHash = null;
        asset.Width = item.Metadata.Width;
        asset.Height = item.Metadata.Height;
        asset.DurationMilliseconds = item.Metadata.DurationMilliseconds;
        asset.FrameRate = item.Metadata.FrameRate;
        asset.CameraModel = NullIfEmpty(item.Metadata.CameraModel);
        asset.Latitude = item.Metadata.Latitude;
        asset.Longitude = item.Metadata.Longitude;
        asset.ThumbnailPath = item.ThumbnailPath;
        asset.Availability = MediaAvailability.Available;
        asset.LastError = item.Metadata.Error;
        asset.LastIndexedUtc = DateTimeOffset.UtcNow;
        if (item.MediaType == MediaType.Audio)
        {
            asset.MusicDetails ??= new MusicDetails();
            asset.MusicDetails.Title = NullIfEmpty(item.Metadata.Title) ?? Path.GetFileNameWithoutExtension(item.FileName);
            asset.MusicDetails.Artist = NullIfEmpty(item.Metadata.Artist);
            asset.MusicDetails.Album = NullIfEmpty(item.Metadata.Album);
            asset.MusicDetails.Genre ??= NullIfEmpty(item.Metadata.Genre);
            asset.MusicDetails.TrackNumber = item.Metadata.TrackNumber;
            asset.MusicDetails.Year = item.Metadata.Year;
        }
    }

    private static MediaFolder EnsureFolder(PersonalDamDbContext db, MediaSource source, string fullPath,
        IDictionary<string, MediaFolder> cache)
    {
        if (cache.TryGetValue(fullPath, out var existing)) return existing;
        var parentPath = Directory.GetParent(fullPath)?.FullName;
        MediaFolder? parent = null;
        if (!string.IsNullOrWhiteSpace(parentPath) && !PathComparer.Equals(parentPath, source.RootPath) && IsUnder(source.RootPath, parentPath))
            parent = EnsureFolder(db, source, parentPath, cache);
        var parsed = FolderDateParser.Parse(Path.Combine(fullPath, "item.media"), source.RootPath);
        var folder = new MediaFolder { MediaSourceId = source.Id, Parent = parent, FullPath = fullPath, Name = new DirectoryInfo(fullPath).Name,
            FolderYear = parsed.Year, FolderMonth = parsed.Month };
        db.MediaFolders.Add(folder);
        cache[fullPath] = folder;
        return folder;
    }

    private IEnumerable<string> EnumerateMediaFiles(string root, MutableResult result, CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        var visited = new HashSet<string>(PathComparer);
        pending.Push(Path.GetFullPath(root));
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            if (!visited.Add(current) || IsUnder(appPaths.Root, current)) continue;
            string[] files;
            string[] directories;
            try
            {
                var info = new DirectoryInfo(current);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 && !PathComparer.Equals(current, root)) continue;
                result.Folders.Add(current);
                files = Directory.GetFiles(current);
                directories = Directory.GetDirectories(current);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
            {
                DirectorySkipped(logger, ex);
                result.IncompleteEnumeration = true;
                result.IncrementErrors();
                continue;
            }
            foreach (var file in files)
                if (MediaClassifier.IsSupportedMediaPath(file)) yield return file;
            foreach (var directory in directories) pending.Push(directory);
        }
    }

    private async Task<bool> SyncFoldersAsync(MediaSource source, MutableResult result, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        var known = await db.MediaFolders.Where(folder => folder.MediaSourceId == source.Id)
            .ToDictionaryAsync(folder => folder.FullPath, PathComparer, token);
        foreach (var path in result.Folders)
        {
            token.ThrowIfCancellationRequested();
            if (!PathComparer.Equals(path, source.RootPath)) EnsureFolder(db, source, path, known);
        }
        if (!result.IncompleteEnumeration)
        {
            // Removing stale folder rows leaves asset annotations intact via ON DELETE SET NULL.
            db.MediaFolders.RemoveRange(known.Values.Where(folder => folder.Id != 0 && !result.Folders.Contains(folder.FullPath)));
        }
        return await db.SaveChangesAsync(token) > 0;
    }

    private async Task<Dictionary<string, ExistingAsset>> LoadExistingIndexAsync(long sourceId, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.MediaAssets.AsNoTracking().Where(x => x.MediaSourceId == sourceId)
            .Select(x => new ExistingAsset(x.Id, x.FilePath, x.FileSize, x.FileModifiedUtc, x.Availability))
            .ToDictionaryAsync(x => x.Path, PathComparer, cancellationToken);
    }

    private async Task MarkDisconnectedAsync(long sourceId, DateTimeOffset started, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.MediaSources.Where(x => x.Id == sourceId).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.IsAvailable, false).SetProperty(x => x.LastScanUtc, started).SetProperty(x => x.LastScanError, "Kaynak kullanılamıyor."), cancellationToken);
        await db.MediaAssets.Where(x => x.MediaSourceId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Availability, MediaAvailability.SourceDisconnected), cancellationToken);
    }

    private async Task MarkConnectedAsync(long sourceId, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.MediaSources.Where(x => x.Id == sourceId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAvailable, true).SetProperty(x => x.LastScanError, (string?)null), cancellationToken);
    }

    private async Task MarkMissingAsync(long sourceId, IEnumerable<long> missingIds, CancellationToken cancellationToken)
    {
        foreach (var batch in missingIds.Chunk(400))
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await db.MediaAssets.Where(x => x.MediaSourceId == sourceId && batch.Contains(x.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Availability, MediaAvailability.Missing), cancellationToken);
        }
    }

    private async Task CompleteScanAsync(long sourceId, DateTimeOffset started, MutableResult result, bool cancelled,
        CancellationToken cancellationToken, string? error = null)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        db.ScanHistory.Add(new ScanHistory { MediaSourceId = sourceId, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
            DiscoveredCount = result.Discovered, AddedCount = result.Added, UpdatedCount = result.Updated,
            SkippedCount = result.Skipped, ErrorCount = result.Errors, WasCancelled = cancelled, ErrorSummary = error });
        await db.MediaSources.Where(x => x.Id == sourceId).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LastScanUtc, DateTimeOffset.UtcNow).SetProperty(x => x.LastScanError, error), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Report(long sourceId, string path, MutableResult result, IProgress<ScanProgress>? progress) =>
        progress?.Report(new ScanProgress(sourceId, path, result.Discovered, result.Processed, result.Added, result.Updated, result.Errors));

    private static bool IsUnder(string parent, string candidate)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(parent), Path.GetFullPath(candidate));
        return relative == "." || (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();


    private sealed record ExistingAsset(long Id, string Path, long FileSize, DateTimeOffset FileModifiedUtc, MediaAvailability Availability);
    private sealed record PreparedAsset(string Path, string FileName, string Extension, string DirectoryPath, MediaType MediaType,
        long FileSize, DateTimeOffset CreatedUtc, DateTimeOffset ModifiedUtc, MediaMetadataSnapshot Metadata,
        PartialMediaDate FolderDate, PartialMediaDate ResolvedDate, string? ThumbnailPath);

    private sealed class MutableResult
    {
        private int _discovered, _processed, _added, _updated, _skipped, _errors;
        public int Discovered => Volatile.Read(ref _discovered);
        public int Processed => Volatile.Read(ref _processed);
        public int Added => Volatile.Read(ref _added);
        public int Updated => Volatile.Read(ref _updated);
        public int Skipped => Volatile.Read(ref _skipped);
        public int Errors => Volatile.Read(ref _errors);
        public bool IncompleteEnumeration { get; set; }
        public bool FolderTreeChanged { get; set; }
        public HashSet<string> Folders { get; } = new(PathComparer);
        public void IncrementDiscovered() => Interlocked.Increment(ref _discovered);
        public void IncrementProcessed() => Interlocked.Increment(ref _processed);
        public void AddPersisted(int added, int updated)
        {
            Interlocked.Add(ref _added, added);
            Interlocked.Add(ref _updated, updated);
        }
        public void IncrementSkipped() => Interlocked.Increment(ref _skipped);
        public void IncrementErrors() => Interlocked.Increment(ref _errors);
        public void Add(ScanResult value) { Interlocked.Add(ref _discovered, value.Discovered); Interlocked.Add(ref _added, value.Added); Interlocked.Add(ref _updated, value.Updated); Interlocked.Add(ref _skipped, value.Skipped); Interlocked.Add(ref _errors, value.Errors); }
        public ScanResult ToResult(bool cancelled) => new(Discovered, Added, Updated, Skipped, Errors, cancelled, FolderTreeChanged);
    }
}
