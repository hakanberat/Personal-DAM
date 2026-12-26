using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Core.Interfaces;

public interface IDatabaseInitializer { Task InitializeAsync(CancellationToken cancellationToken = default); }

public interface IMediaCatalog
{
    Task<IReadOnlyList<MediaSource>> GetSourcesAsync(CancellationToken cancellationToken = default);
    Task<MediaSource> AddSourceAsync(string path, CancellationToken cancellationToken = default);
    Task RemoveSourceAsync(long sourceId, CancellationToken cancellationToken = default);
    Task RelocateSourceAsync(long sourceId, string rootPath, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MediaAsset>> QueryAssetsAsync(MediaQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<long>> QueryAudioQueueAsync(MediaQuery query, CancellationToken cancellationToken = default);
    Task<MediaAsset?> FindAssetAsync(long assetId, CancellationToken cancellationToken = default);
    Task SetThumbnailPathAsync(long assetId, string? thumbnailPath, CancellationToken cancellationToken = default);
    Task UpdateDescriptionAsync(IReadOnlyCollection<long> assetIds, string? description, CancellationToken cancellationToken = default);
    Task UpdateDateOverrideAsync(long assetId, PartialMediaDate? mediaDate, CancellationToken cancellationToken = default);
    Task AddTagsAsync(IReadOnlyCollection<long> assetIds, IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default);
    Task UpdateMusicNotesAsync(long assetId, MusicNotes notes, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PlaylistSummary>> GetPlaylistsAsync(CancellationToken cancellationToken = default);
    Task<long> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default);
    Task DeletePlaylistAsync(long playlistId, CancellationToken cancellationToken = default);
    Task UpdatePlaylistItemsAsync(long playlistId, IReadOnlyCollection<long> assetIds, bool add, CancellationToken cancellationToken = default);
    Task<long> GetPlaybackPositionAsync(long assetId, CancellationToken cancellationToken = default);
    Task SavePlaybackPositionAsync(long assetId, long positionMilliseconds, CancellationToken cancellationToken = default);
    Task<LibraryStatistics> GetStatisticsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SourceTreeNode>> GetSourceTreeAsync(CancellationToken cancellationToken = default);
}

public interface IMediaScanner
{
    Task<ScanResult> ScanSourceAsync(long sourceId, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default);
    Task<ScanResult> ScanAllAsync(IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default);
}

public interface IMediaMetadataReader { Task<MediaMetadataSnapshot> ReadAsync(string path, MediaType mediaType, CancellationToken cancellationToken = default); }

public interface IThumbnailService
{
    string CacheRoot { get; }
    Task<string?> GetOrCreateAsync(MediaAsset asset, CancellationToken cancellationToken = default);
    Task<long> GetCacheSizeAsync(CancellationToken cancellationToken = default);
    Task ClearAsync(CancellationToken cancellationToken = default);
}

public interface IFolderPickerService
{
    Task<string?> PickFolderAsync(CancellationToken cancellationToken = default);
    Task OpenFolderAsync(string path, CancellationToken cancellationToken = default);
}

public interface IMediaPlaybackService : IAsyncDisposable
{
    event EventHandler? StateChanged;
    event EventHandler? PlaybackEnded;
    event EventHandler? PlaybackFailed;
    bool IsPlaying { get; }
    double Volume { get; set; }
    double PlaybackRate { get; set; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    string? CurrentPath { get; }
    RepeatMode RepeatMode { get; set; }
    Task PlayAsync(string path, TimeSpan? startPosition = null, CancellationToken cancellationToken = default);
    void Pause();
    void ResumePlayback();
    void StopPlayback();
    void Seek(TimeSpan position);
    void ToggleMute();
}

public interface IApplicationSettingsService
{
    Task<T> GetAsync<T>(string key, T defaultValue, CancellationToken cancellationToken = default);
    Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default);
}

public interface IBackupService
{
    Task<string> CreateBackupAsync(string destinationDirectory, CancellationToken cancellationToken = default);
    Task RestoreBackupAsync(string backupPath, CancellationToken cancellationToken = default);
}

public interface IDuplicateDetectionService { Task<IReadOnlyList<DuplicateGroup>> FindDuplicatesAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default); }

public interface IMediaWatcherService : IAsyncDisposable
{
    event EventHandler? LibraryChanged;
    Task StartAsync(CancellationToken cancellationToken = default);
    Task RefreshAsync();
    Task StopAsync();
}
