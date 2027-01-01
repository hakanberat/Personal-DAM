using PersonalDAM.Core.Enums;

namespace PersonalDAM.Core.Entities;

public sealed class MediaAsset
{
    public long Id { get; set; }
    public long MediaSourceId { get; set; }
    public long? MediaFolderId { get; set; }
    public required string FilePath { get; set; }
    public required string FileName { get; set; }
    public required string Extension { get; set; }
    public MediaType MediaType { get; set; }
    public long FileSize { get; set; }
    public DateTimeOffset FileCreatedUtc { get; set; }
    public DateTimeOffset FileModifiedUtc { get; set; }
    public DateTimeOffset? CaptureDateUtc { get; set; }
    public DateTimeOffset? MetadataDateUtc { get; set; }
    public DateTimeOffset? UserDateOverrideUtc { get; set; }
    public int? UserDateOverrideYear { get; set; }
    public int? UserDateOverrideMonth { get; set; }
    public DatePrecision UserDateOverridePrecision { get; set; }
    public int? FolderYear { get; set; }
    public int? FolderMonth { get; set; }
    public DatePrecision EffectiveDatePrecision { get; set; }
    public DateTimeOffset? EffectiveDateUtc { get; set; }
    public int? EffectiveYear { get; set; }
    public int? EffectiveMonth { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public long? DurationMilliseconds { get; set; }
    public double? FrameRate { get; set; }
    public string? CameraModel { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? ThumbnailPath { get; set; }
    public string? Description { get; set; }
    public MediaAvailability Availability { get; set; } = MediaAvailability.Available;
    public string? ContentHash { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset LastIndexedUtc { get; set; }
    public MediaSource? MediaSource { get; set; }
    public MediaFolder? MediaFolder { get; set; }
    public MusicDetails? MusicDetails { get; set; }
    public ICollection<MediaTag> MediaTags { get; } = [];
}
