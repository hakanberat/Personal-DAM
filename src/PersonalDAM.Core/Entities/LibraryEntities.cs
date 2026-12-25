namespace PersonalDAM.Core.Entities;

public sealed class MediaSource
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public required string RootPath { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsAutomaticScanEnabled { get; set; } = true;
    public DateTimeOffset? LastScanUtc { get; set; }
    public string? LastScanError { get; set; }
    public ICollection<MediaAsset> MediaAssets { get; } = [];
    public ICollection<MediaFolder> MediaFolders { get; } = [];
}

public sealed class MediaFolder
{
    public long Id { get; set; }
    public long MediaSourceId { get; set; }
    public long? ParentId { get; set; }
    public required string FullPath { get; set; }
    public required string Name { get; set; }
    public int? FolderYear { get; set; }
    public int? FolderMonth { get; set; }
    public MediaSource? MediaSource { get; set; }
    public MediaFolder? Parent { get; set; }
    public ICollection<MediaFolder> Children { get; } = [];
    public ICollection<MediaAsset> MediaAssets { get; } = [];
}

public sealed class Tag
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public ICollection<MediaTag> MediaTags { get; } = [];
}

public sealed class MediaTag
{
    public long MediaAssetId { get; set; }
    public long TagId { get; set; }
    public MediaAsset? MediaAsset { get; set; }
    public Tag? Tag { get; set; }
}
