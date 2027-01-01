namespace PersonalDAM.Core.Entities;

public sealed class MusicDetails
{
    public long MediaAssetId { get; set; }
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Genre { get; set; }
    public int? TrackNumber { get; set; }
    public int? Year { get; set; }
    public string? AlbumArtworkPath { get; set; }
    public string? AiPrompt { get; set; }
    public string? NegativePrompt { get; set; }
    public string? Lyrics { get; set; }
    public string? AiModel { get; set; }
    public string? VersionNumber { get; set; }
    public string? CreationNotes { get; set; }
    public bool IsPublished { get; set; }
    public MediaAsset? MediaAsset { get; set; }
}

public sealed class Playlist
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public ICollection<PlaylistItem> Items { get; } = [];
}

public sealed class PlaylistItem
{
    public long PlaylistId { get; set; }
    public long MediaAssetId { get; set; }
    public int SortOrder { get; set; }
    public Playlist? Playlist { get; set; }
    public MediaAsset? MediaAsset { get; set; }
}

public sealed class PlaybackHistory
{
    public long Id { get; set; }
    public long MediaAssetId { get; set; }
    public long PositionMilliseconds { get; set; }
    public DateTimeOffset LastPlayedUtc { get; set; }
    public MediaAsset? MediaAsset { get; set; }
}
