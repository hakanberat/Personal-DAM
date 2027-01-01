using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Desktop.ViewModels;

public sealed partial class PhotoViewerViewModel(IMediaCatalog catalog, IFolderPickerService folderPicker) : ObservableObject
{
    private readonly List<MediaAsset> _queue = [];
    private int _index;
    private IDispatcherTimer? _slideshowTimer;

    [ObservableProperty] public partial MediaAsset? Asset { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = string.Empty;
    [ObservableProperty] public partial string Path { get; set; } = string.Empty;
    [ObservableProperty] public partial string MetadataText { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsInfoVisible { get; set; }
    [ObservableProperty] public partial bool IsSlideshowRunning { get; set; }
    [ObservableProperty] public partial double Rotation { get; set; }

    public async Task InitializeAsync(MediaAsset asset)
    {
        Asset = asset;
        var assets = await catalog.QueryAssetsAsync(new MediaQuery(MediaType: MediaType.Photo, SourceId: asset.MediaSourceId,
            FolderPath: System.IO.Path.GetDirectoryName(asset.FilePath), SortBy: "date", Descending: false, Take: 2000));
        _queue.Clear(); _queue.AddRange(assets);
        _index = _queue.FindIndex(x => x.Id == asset.Id);
        if (_index < 0) { _queue.Insert(0, asset); _index = 0; }
        Apply(asset);
    }

    [RelayCommand] private Task PreviousAsync() => MoveAsync(-1);
    [RelayCommand] private Task NextAsync() => MoveAsync(1);

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (Asset is not null) await folderPicker.OpenFolderAsync(Asset.FilePath);
    }

    [RelayCommand] private void ToggleInfo() => IsInfoVisible = !IsInfoVisible;
    [RelayCommand] private void Rotate() => Rotation = (Rotation + 90) % 360;

    [RelayCommand]
    private void ToggleSlideshow()
    {
        if (_slideshowTimer is null && Application.Current?.Dispatcher is { } dispatcher)
        {
            _slideshowTimer = dispatcher.CreateTimer();
            _slideshowTimer.Interval = TimeSpan.FromSeconds(4);
            _slideshowTimer.Tick += async (_, _) => await MoveAsync(1);
        }
        IsSlideshowRunning = !IsSlideshowRunning;
        if (IsSlideshowRunning) _slideshowTimer?.Start(); else _slideshowTimer?.Stop();
    }

    private Task MoveAsync(int direction)
    {
        if (_queue.Count == 0) return Task.CompletedTask;
        _index = (_index + direction + _queue.Count) % _queue.Count;
        Apply(_queue[_index]);
        return Task.CompletedTask;
    }

    private void Apply(MediaAsset asset)
    {
        Asset = asset; Title = asset.FileName; Path = asset.FilePath; Rotation = 0;
        var capture = asset.CaptureDateUtc?.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture) ?? "—";
        var folderDate = asset.FolderYear is null ? "—" : $"{asset.FolderYear}/{asset.FolderMonth?.ToString("00", System.Globalization.CultureInfo.InvariantCulture) ?? "??"}";
        var coordinates = asset.Latitude is null ? "—" : $"{asset.Latitude:0.######}, {asset.Longitude:0.######}";
        MetadataText = $"Dosya: {asset.FileName}\nBoyut: {asset.FileSize:N0} bayt\nÇözünürlük: {asset.Width ?? 0} × {asset.Height ?? 0}\nÇekim tarihi: {capture}\nKlasör tarihi: {folderDate}\nKamera: {asset.CameraModel ?? "—"}\nGPS: {coordinates}\n\n{asset.Description}";
    }

    public void Stop() { _slideshowTimer?.Stop(); IsSlideshowRunning = false; }
}
