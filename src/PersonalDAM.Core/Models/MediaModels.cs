using PersonalDAM.Core.Enums;

namespace PersonalDAM.Core.Models;

public readonly record struct PartialMediaDate(DateTimeOffset? Instant, int? Year, int? Month, DatePrecision Precision, string Source);

public sealed record MediaMetadataSnapshot(
    DateTimeOffset? CaptureDateUtc, int? Width, int? Height, long? DurationMilliseconds, double? FrameRate,
    string? CameraModel, double? Latitude, double? Longitude, string? Title, string? Artist, string? Album,
    string? Genre, int? TrackNumber, int? Year, string? Error = null, DateTimeOffset? MetadataDateUtc = null);

public sealed record ScanProgress(long SourceId, string CurrentPath, int Discovered, int Processed, int Added, int Updated, int Errors, bool IsCompleted = false);

public sealed record MediaQuery(
    string? SearchText = null, MediaType? MediaType = null, long? SourceId = null,
    int? Year = null, int? Month = null, DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null, long? MinimumFileSize = null, long? MaximumFileSize = null,
    long? MinimumDurationMilliseconds = null, long? MaximumDurationMilliseconds = null,
    string SortBy = "date", bool Descending = true, int Skip = 0, int Take = 500,
    int? MinimumWidth = null, int? MinimumHeight = null, string? Camera = null, string? Orientation = null,
    string? FolderPath = null, bool HasCoordinates = false, long? PlaylistId = null,
    string? Artist = null, string? MusicAlbum = null);

public sealed record DuplicateCandidate(long MediaAssetId, string FilePath, long FileSize, string Hash);
public sealed record DuplicateGroup(string Hash, long FileSize, IReadOnlyList<DuplicateCandidate> Files);
public sealed record LibraryStatistics(long AssetCount, long PhotoCount, long VideoCount, long AudioCount, long TotalBytes, long ThumbnailBytes);
public sealed record SourceTreeNode(long SourceId, string Name, string FullPath, bool IsAvailable, IReadOnlyList<FolderTreeNode> Folders);
public sealed record FolderTreeNode(long Id, string Name, string FullPath, int? Year, int? Month, IReadOnlyList<FolderTreeNode> Children);
public sealed record ScanResult(int Discovered, int Added, int Updated, int Skipped, int Errors, bool WasCancelled, bool FolderTreeChanged = false);
public sealed record PlaylistSummary(long Id, string Name, int Count);
public sealed record MusicNotes(string? Prompt, string? NegativePrompt, string? Lyrics, string? Model, string? Genre,
    string? Version, string? Notes, bool IsPublished);
