using System.Globalization;
using Microsoft.Extensions.Logging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;
using PersonalDAM.Desktop.Localization;
using PersonalDAM.Desktop.Models;

namespace PersonalDAM.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    private static readonly SemaphoreSlim ThumbnailGate = new(4, 4);
    private static readonly Action<ILogger, string, Exception?> LibraryError = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(1100, "LibraryOperationFailed"), "Library operation {Operation} failed");
    private long? _playlistId;
    private bool _changingTrack;
    public string[] OrientationOptions { get; } = [AppResources.Get("All"), AppResources.Get("Landscape"), AppResources.Get("Portrait")];
    public string CacheLocation => _thumbnailService.CacheRoot;
    private void WatcherLibraryChanged(object? sender, EventArgs e) => DispatchToPage(async () =>
    {
        if (_disposed || _removingSource || IsBusy || HasSelection) return;
        try
        {
            await RefreshSourcesAsync();
            await LoadAssetsAsync(true);
            if (IsMapSection) await LoadMapAsync();
            if (IsSettingsSection) await LoadStatisticsAsync();
        }
        catch (Exception ex) { await ReportLibraryErrorAsync("WatcherRefresh", ex); }
    });
    [ObservableProperty] public partial string? SelectedOrientation { get; set; }
    [ObservableProperty] public partial string? FilterCamera { get; set; }
    [ObservableProperty] public partial string? FilterArtist { get; set; }
    [ObservableProperty] public partial string? FilterMusicAlbum { get; set; }
    [ObservableProperty] public partial string? MinimumSize { get; set; }
    [ObservableProperty] public partial string? MaximumMinutes { get; set; }
    [ObservableProperty] public partial string? MinimumResolution { get; set; }
    [ObservableProperty] public partial string? FromDate { get; set; }
    [ObservableProperty] public partial string? ToDate { get; set; }
    [ObservableProperty] public partial SourceItemViewModel? FilterSource { get; set; }

    public void SetGalleryWidth(double width)
    {
        if (_disposed || width <= 100 || Math.Abs(_galleryWidth - width) < 24) return;
        _galleryWidth = width;
        RebuildGalleryRows();
    }

    private MediaCardViewModel MakeCard(MediaAsset asset, CancellationToken token = default)
    {
        MediaCardViewModel? card = null;
        card = new MediaCardViewModel(asset, OpenCardAsync, SelectionChanged)
        {
            LoadThumbnail = () => LoadThumbnailAsync(card!, token)
        };
        if (card.IsAudio && asset.MusicDetails?.AlbumArtworkPath is { } artwork && File.Exists(artwork))
            card.ThumbnailPath = artwork;
        else if (card.ThumbnailPath is { } path && !File.Exists(path)) card.ThumbnailPath = null;
        return card;
    }

    private async Task LoadThumbnailAsync(MediaCardViewModel card, CancellationToken token)
    {
        if (_disposed || token.IsCancellationRequested || card.IsUnavailable || card.ThumbnailPath is not null) return;
        try
        {
            await ThumbnailGate.WaitAsync(token);
            try
            {
                if (card.ThumbnailPath is not null) return;
                var path = await Task.Run(() => _thumbnailService.GetOrCreateAsync(card.Asset, token), token);
                if (_disposed || token.IsCancellationRequested || path is null) return;
                card.ThumbnailPath = path;
                await Task.Run(() => _catalog.SetThumbnailPathAsync(card.Id, path, token), token);
            }
            finally { ThumbnailGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { LogLibraryError("Thumbnail", ex); }
    }

    private void LogLibraryError(string operation, Exception ex) => LibraryError(_logger, operation, ex);

    private async Task ReportLibraryErrorAsync(string operation, Exception ex)
    {
        LogLibraryError(operation, ex);
        if (!_disposed) await _interaction.ShowErrorAsync(AppResources.Get("ArchiveOperationError"));
    }

    [RelayCommand]
    private async Task LocateSourceAsync(SourceItemViewModel? source)
    {
        if (source is null || IsBusy) return;
        try
        {
            var path = await _folderPicker.PickFolderAsync();
            if (path is null) return;
            await _catalog.RelocateSourceAsync(source.Id, path);
            await _watcher.RefreshAsync();
            await ScanSourceInternalAsync(source.Id);
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
    }

    [RelayCommand]
    private async Task EditDateAsync()
    {
        var ids = SelectedIds();
        if (ids.Length == 0) return;
        var input = await _interaction.PromptAsync(AppResources.Get("Date"), AppResources.Get("DateHelp"), AppResources.Get("Save"), AppResources.Get("Cancel"));
        if (input is null) return;
        PartialMediaDate? date = null;
        var value = input.Trim();
        if (value.Length != 0)
        {
            var parsed = ParseDate(value);
            if (parsed is null && value.Length is 4 or 7) parsed = ParseDate(value + (value.Length == 4 ? "-01-01" : "-01"));
            if (parsed is not { } day || day.Year is < 1800 or > 2200)
            {
                await _interaction.ShowErrorAsync(AppResources.Get("DateHelp"));
                return;
            }
            var precision = value.Length == 4 ? DatePrecision.Year : value.Length == 7 ? DatePrecision.Month : DatePrecision.Day;
            date = new PartialMediaDate(precision == DatePrecision.Day ? day : null, day.Year,
                precision == DatePrecision.Year ? null : day.Month, precision, "user");
        }
        foreach (var id in ids) await _catalog.UpdateDateOverrideAsync(id, date);
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task OpenMapItemAsync(MapPointViewModel? point)
    {
        if (point is not null && await _catalog.FindAssetAsync(point.Id) is { } asset) await OpenCardAsync(MakeCard(asset));
    }

    [RelayCommand]
    private async Task CreatePlaylistAsync()
    {
        var name = await _interaction.PromptAsync(AppResources.Get("Playlists"), AppResources.Get("Name"), AppResources.Get("Save"), AppResources.Get("Cancel"));
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            _playlistId = await _catalog.CreatePlaylistAsync(name);
            await _catalog.UpdatePlaylistItemsAsync(_playlistId.Value, SelectedIds(), true);
            await LoadAssetsAsync(true);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException) { await _interaction.ShowErrorAsync(AppResources.Get("DuplicateName")); }
    }

    [RelayCommand]
    private async Task ChoosePlaylistAsync(string mode)
    {
        var lists = await _catalog.GetPlaylistsAsync();
        if (lists.Count == 0) { await CreatePlaylistAsync(); return; }
        var text = string.Join(Environment.NewLine, lists.Select((list, i) => $"{i + 1}. {list.Name} ({list.Count})"));
        var answer = await _interaction.PromptAsync(AppResources.Get("Playlists"), text, AppResources.Get("Apply"), AppResources.Get("Cancel"));
        if (!int.TryParse(answer, out var index) || index < 1 || index > lists.Count) return;
        var list = lists[index - 1];
        if (mode == "add") await _catalog.UpdatePlaylistItemsAsync(list.Id, SelectedIds(), true);
        else _playlistId = list.Id;
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task ResetPlaylistAsync()
    {
        _playlistId = null;
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task RemovePlaylistSelectionAsync()
    {
        if (_playlistId is { } id) await _catalog.UpdatePlaylistItemsAsync(id, SelectedIds(), false);
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task EditMusicNotesAsync()
    {
        var id = SelectedIds().FirstOrDefault();
        if (id > 0 && await _catalog.FindAssetAsync(id) is { MusicDetails: not null } track)
            await _interaction.ShowMusicNotesAsync(track);
    }

    [RelayCommand]
    private async Task SetThumbnailQualityAsync()
    {
        var current = await _settings.GetAsync("ThumbnailQuality", 640);
        var input = await _interaction.PromptAsync(AppResources.Get("ThumbnailQuality"), "320–1024 px", AppResources.Get("Save"), AppResources.Get("Cancel"),
            current.ToString(CultureInfo.InvariantCulture));
        if (!int.TryParse(input, out var value) || value is < 320 or > 1024) return;
        await _settings.SetAsync("ThumbnailQuality", value);
        await ClearCacheAsync();
    }

    private void PlaybackEnded(object? sender, EventArgs e)
    {
        var endedPath = _playback.CurrentPath;
        DispatchToPage(async () =>
        {
            if (_currentTrack is not { } track || endedPath != track.FilePath || _playback.CurrentPath != endedPath) return;
            await ChangeTrackAsync(async token =>
            {
                if (_playback.RepeatMode == RepeatMode.One) { _playback.Seek(TimeSpan.Zero); _playback.ResumePlayback(); }
                else await MoveTrackCoreAsync(1, _playback.RepeatMode == RepeatMode.All, token);
            });
        });
    }

    private void PlaybackFailed(object? sender, EventArgs e)
    {
        var failedPath = _playback.CurrentPath;
        DispatchToPage(async () =>
        {
            if (_currentTrack is not { } track || failedPath != track.FilePath || _playback.CurrentPath != failedPath) return;
            await ChangeTrackAsync(async token =>
            {
                _failedTracks.Add(track.Id);
                await MoveTrackCoreAsync(1, _playback.RepeatMode == RepeatMode.All, token);
                if (_playback.CurrentPath is null) await _interaction.ShowErrorAsync(AppResources.Get("PlaybackFailed"));
            });
        });
    }

    private static long? ParsePositive(string? value, long multiplier, int limit = int.MaxValue) =>
        int.TryParse(value, out var amount) && amount > 0 && amount <= limit ? amount * multiplier : null;

    private static DateTimeOffset? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date.Year < 9999
            ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;

    private static bool IsWithin(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }
}
