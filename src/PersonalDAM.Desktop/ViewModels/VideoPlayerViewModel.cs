using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Desktop.ViewModels;

public sealed partial class VideoPlayerViewModel(IMediaCatalog catalog, IFolderPickerService folderPicker, IMediaPlaybackService playback,
    IApplicationSettingsService settings) : ObservableObject
{
    private readonly List<MediaAsset> _queue = [];
    private int _index;
    private bool _closed;
    [ObservableProperty] public partial MediaAsset? Asset { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = string.Empty;
    [ObservableProperty] public partial string Details { get; set; } = string.Empty;
    [ObservableProperty] public partial double PlaybackSpeed { get; set; } = 1;

    public async Task InitializeAsync(MediaAsset asset)
    {
        var assets = await catalog.QueryAssetsAsync(new MediaQuery(MediaType: MediaType.Video, SourceId: asset.MediaSourceId,
            FolderPath: Path.GetDirectoryName(asset.FilePath), SortBy: "date", Descending: false, Take: 2000));
        _queue.Clear(); _queue.AddRange(assets);
        _index = _queue.FindIndex(x => x.Id == asset.Id);
        if (_index < 0) { _queue.Insert(0, asset); _index = 0; }
        Apply(asset);
        await PlayCurrentAsync(true);
    }

    [RelayCommand] private async Task PreviousAsync() { await SavePositionAsync(); Move(-1); await PlayCurrentAsync(false); }
    [RelayCommand] private async Task NextAsync() { await SavePositionAsync(); Move(1); await PlayCurrentAsync(false); }
    [RelayCommand] private void Rewind() => playback.Seek(playback.Position - TimeSpan.FromSeconds(10));
    [RelayCommand] private void Forward() => playback.Seek(playback.Position + TimeSpan.FromSeconds(10));

    [RelayCommand] private async Task OpenFolderAsync() { if (Asset is not null) await folderPicker.OpenFolderAsync(Asset.FilePath); }

    partial void OnPlaybackSpeedChanged(double value) => playback.PlaybackRate = value;

    public async Task CloseAsync()
    {
        if (_closed) return;
        _closed = true;
        try { await SavePositionAsync(); }
        finally { playback.StopPlayback(); }
    }

    private async Task PlayCurrentAsync(bool resume)
    {
        if (Asset is null) return;
        var position = resume && await settings.GetAsync("ResumePlayback", true) ? await catalog.GetPlaybackPositionAsync(Asset.Id) : 0;
        if (!_closed) await playback.PlayAsync(Asset.FilePath, startPosition: TimeSpan.FromMilliseconds(position));
    }

    private Task SavePositionAsync() => Asset is null ? Task.CompletedTask : catalog.SavePlaybackPositionAsync(Asset.Id, (long)playback.Position.TotalMilliseconds);
    private void Move(int direction) { if (_queue.Count == 0) return; _index = (_index + direction + _queue.Count) % _queue.Count; Apply(_queue[_index]); }
    private void Apply(MediaAsset asset)
    {
        Asset = asset; Title = asset.FileName;
        Details = $"{asset.Width ?? 0} × {asset.Height ?? 0} · {TimeSpan.FromMilliseconds(asset.DurationMilliseconds ?? 0).ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)} · {asset.FrameRate?.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) ?? "—"} fps";
    }
}
