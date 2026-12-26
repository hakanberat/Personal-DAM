using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;
using Microsoft.Extensions.Logging;
using PersonalDAM.Desktop.Localization;
using PersonalDAM.Desktop.Models;
using PersonalDAM.Desktop.Services;

namespace PersonalDAM.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int PageSize = 120;
    private readonly IDatabaseInitializer _databaseInitializer;
    private readonly IMediaCatalog _catalog;
    private readonly IMediaScanner _scanner;
    private readonly IThumbnailService _thumbnailService;
    private readonly IFolderPickerService _folderPicker;
    private readonly IMediaPlaybackService _playback;
    private readonly IApplicationSettingsService _settings;
    private readonly IBackupService _backup;
    private readonly IDuplicateDetectionService _duplicates;
    private readonly IMediaWatcherService _watcher;
    private readonly IUserInteractionService _interaction;
    private readonly ILogger<MainViewModel> _logger;
    private readonly LatestGalleryRequest _galleryRequest = new();
    private readonly List<MediaCardViewModel> _loadedCards = [];
    private MusicPlaybackOrder? _audioQueue;
    private MediaQuery? _galleryQuery;
    private readonly HashSet<long> _failedTracks = [];
    private readonly CancellationTokenSource _playbackLifetime = new();
    private Task _automaticScanUpdate = Task.CompletedTask;
    private readonly Dictionary<string, bool> _folderExpansion = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _scanCancellation;
    private CancellationTokenSource? _searchCancellation;
    private IDispatcherTimer? _playerTimer;
    private IDispatcher? _dispatcher;
    private bool _initialized;
    private bool _disposed;
    private bool _removingSource;
    private bool _restoringDatabase;
    private int _sourceRefresh;
    private bool _loadingPage;
    private bool _settingUp;
    private bool _hasNextPage = true;
    private double _galleryWidth = 1180;
    private FolderItemViewModel? _selectedFolder;
    private MediaCardViewModel? _currentTrack;

    public MainViewModel(IDatabaseInitializer databaseInitializer, IMediaCatalog catalog, IMediaScanner scanner,
        IThumbnailService thumbnailService, IFolderPickerService folderPicker, IMediaPlaybackService playback,
        IApplicationSettingsService settings, IBackupService backup, IDuplicateDetectionService duplicates,
        IMediaWatcherService watcher, IUserInteractionService interaction, ILogger<MainViewModel> logger)
    {
        _settingUp = true;
        _databaseInitializer = databaseInitializer;
        _catalog = catalog;
        _scanner = scanner;
        _thumbnailService = thumbnailService;
        _folderPicker = folderPicker;
        _playback = playback;
        _settings = settings;
        _backup = backup;
        _duplicates = duplicates;
        _watcher = watcher;
        _interaction = interaction;
        _logger = logger;
        NavigationItems =
        [
            new(MainSection.Archive, AppResources.Get("Archive"), "icon_folder.png"),
            new(MainSection.Map, AppResources.Get("Map"), "icon_map.png"),
            new(MainSection.Music, AppResources.Get("Music"), "icon_music.png")
        ];
        NavigationItems[0].IsActive = true;
        SortOptions = [AppResources.Get("Date"), AppResources.Get("Name"), AppResources.Get("Size"), AppResources.Get("Duration")];
        ThemeOptions = [AppResources.Get("System"), AppResources.Get("Dark"), AppResources.Get("Light")];
        LanguageOptions = ["Türkçe", "English"];
        SelectedSort = SortOptions[0];
        SelectedTheme = ThemeOptions[1];
        SelectedLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "Türkçe" : "English";
        Volume = .85;
        ThumbnailSize = 230;
        _playback.StateChanged += PlaybackStateChanged;
        _playback.PlaybackEnded += PlaybackEnded;
        _playback.PlaybackFailed += PlaybackFailed;
        _watcher.LibraryChanged += WatcherLibraryChanged;
        _settingUp = false;
    }

    public ObservableCollection<NavigationItem> NavigationItems { get; }
    [ObservableProperty] public partial IReadOnlyList<SourceItemViewModel> Sources { get; set; } = [];
    [ObservableProperty] public partial ObservableCollection<GalleryRowViewModel> GalleryRows { get; set; } = [];
    public ObservableCollection<MapPointViewModel> MapPoints { get; } = [];
    public ObservableCollection<DuplicateGroupViewModel> DuplicateGroups { get; } = [];
    public ObservableCollection<string> SortOptions { get; }
    public ObservableCollection<string> ThemeOptions { get; }
    public ObservableCollection<string> LanguageOptions { get; }

    [ObservableProperty] public partial MainSection CurrentSection { get; set; } = MainSection.Archive;
    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedSort { get; set; } = null!;
    [ObservableProperty] public partial string SelectedTheme { get; set; } = null!;
    [ObservableProperty] public partial string SelectedLanguage { get; set; } = null!;
    [ObservableProperty] public partial MediaType? SelectedMediaType { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsFilterVisible { get; set; }
    [ObservableProperty] public partial bool IsListView { get; set; }
    [ObservableProperty] public partial bool AutomaticScanning { get; set; } = true;
    [ObservableProperty] public partial bool ResumePlayback { get; set; } = true;
    [ObservableProperty] public partial double ScanProgress { get; set; }
    [ObservableProperty] public partial string ScanStatus { get; set; } = string.Empty;
    [ObservableProperty] public partial int SelectedCount { get; set; }
    [ObservableProperty] public partial double ThumbnailSize { get; set; }
    [ObservableProperty] public partial string StatisticsText { get; set; } = string.Empty;
    [ObservableProperty] public partial string CacheSizeText { get; set; } = "0 MB";
    [ObservableProperty] public partial string CurrentTrackTitle { get; set; } = "—";
    [ObservableProperty] public partial string CurrentTrackArtist { get; set; } = AppResources.Get("Music");
    [ObservableProperty] public partial string? CurrentTrackArtwork { get; set; }
    [ObservableProperty] public partial double PlayerPositionSeconds { get; set; }
    [ObservableProperty] public partial double PlayerDurationSeconds { get; set; } = 1;
    [ObservableProperty] public partial string PlayerPositionText { get; set; } = "00:00";
    [ObservableProperty] public partial string PlayerDurationText { get; set; } = "00:00";
    [ObservableProperty] public partial double Volume { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; set; }
    [ObservableProperty] public partial bool IsShuffle { get; set; }
    [ObservableProperty] public partial string RepeatText { get; set; } = "↻";
    [ObservableProperty] public partial string DuplicateStatus { get; set; } = string.Empty;

    public string PageTitle => CurrentSection switch
    {
        MainSection.Archive => _selectedFolder?.Name ?? AppResources.Get("Archive"),
        _ => AppResources.Get(CurrentSection.ToString())
    };
    public string Breadcrumb => _selectedFolder?.Path ?? AppResources.Get("AppName");
    public bool HasSources => Sources.Count > 0;
    public bool IsEmptyLibrary => CurrentSection == MainSection.Archive && !HasSources && !IsBusy;
    public bool HasGalleryItems => GalleryRows.Count > 0;
    public bool ShowGallery => IsGallerySection && HasGalleryItems;
    public bool IsGalleryEmpty => IsGallerySection && !IsEmptyLibrary && !HasGalleryItems && !IsBusy && !_loadingPage;
    public bool IsMusicSection => CurrentSection == MainSection.Music;
    public bool IsAllTab => !IsMusicSection && SelectedMediaType is null;
    public bool IsPhotoTab => !IsMusicSection && SelectedMediaType == MediaType.Photo;
    public bool IsVideoTab => !IsMusicSection && SelectedMediaType == MediaType.Video;
    public bool IsAudioTab => !IsMusicSection && SelectedMediaType == MediaType.Audio;
    public bool IsGallerySection => CurrentSection is MainSection.Archive or MainSection.Music;
    public bool IsMapSection => CurrentSection == MainSection.Map;
    public bool IsSettingsSection => CurrentSection == MainSection.Settings;
    public bool HasMapPoints => MapPoints.Count > 0;
    public bool HasSelection => SelectedCount > 0;
    public string PlayPauseIcon => IsPlaying ? "icon_pause.png" : "icon_play.png";
    public string SelectionText => $"{SelectedCount} seçili";

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        _dispatcher = Application.Current?.Dispatcher;
        IsBusy = true;
        try
        {
            await _databaseInitializer.InitializeAsync();
            _settingUp = true;
            var language = await _settings.GetAsync("Language", "tr-TR");
            if (!string.Equals(CultureInfo.CurrentUICulture.Name, language, StringComparison.OrdinalIgnoreCase))
            {
                _interaction.ApplyCulture(language);
                return;
            }
            SelectedLanguage = language.StartsWith("tr", StringComparison.OrdinalIgnoreCase) ? "Türkçe" : "English";
            var theme = await _settings.GetAsync("Theme", AppThemePreference.Dark);
            SelectedTheme = theme switch { AppThemePreference.Light => AppResources.Get("Light"), AppThemePreference.System => AppResources.Get("System"), _ => AppResources.Get("Dark") };
            ApplyTheme(theme);
            AutomaticScanning = await _settings.GetAsync("AutomaticScanning", true);
            ResumePlayback = await _settings.GetAsync("ResumePlayback", true);
            IsListView = await _settings.GetAsync("ListView", false);
            ThumbnailSize = await _settings.GetAsync("ThumbnailSize", 230d);
            Volume = await _settings.GetAsync("Volume", .85d);
            _settingUp = false;
            await RefreshSourcesAsync();
            await LoadAssetsAsync(true);
            await LoadStatisticsAsync();
            if (AutomaticScanning) await _watcher.StartAsync();
            StartPlayerTimer();
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
        finally { IsBusy = false; NotifyState(); }
    }

    [RelayCommand]
    private async Task AddSourceAsync()
    {
        try
        {
            var path = await _folderPicker.PickFolderAsync();
            if (string.IsNullOrWhiteSpace(path)) return;
            var source = await _catalog.AddSourceAsync(path);
            await RefreshSourcesAsync();
            await ScanSourceInternalAsync(source.Id);
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
    }

    [RelayCommand]
    private async Task RemoveSourceAsync(SourceItemViewModel? source)
    {
        if (source is null) return;
        if (!await _interaction.ConfirmAsync(AppResources.Get("Remove"), AppResources.Get("ConfirmRemoveSource"), AppResources.Get("Remove"), AppResources.Get("Cancel"))) return;
        _removingSource = true;
        _sourceRefresh++;
        _scanCancellation?.Cancel();
        ResetGallery();
        try
        {
            await _catalog.RemoveSourceAsync(source.Id);
            await _watcher.RefreshAsync();
            if (_selectedFolder?.SourceId == source.Id) _selectedFolder = null;
            if (FilterSource?.Id == source.Id) FilterSource = null;
            await RefreshSourcesAsync();
            if (!HasSources)
            {
                CurrentSection = MainSection.Archive;
                foreach (var item in NavigationItems) item.IsActive = item.Section == MainSection.Archive;
            }
            if (IsMapSection) await LoadMapAsync();
            await LoadAssetsAsync(true);
            await LoadStatisticsAsync();
        }
        catch (Exception ex) { await ReportLibraryErrorAsync("RemoveSource", ex); }
        finally
        {
            _removingSource = false;
            NotifyState();
        }
    }

    [RelayCommand]
    private Task RescanSourceAsync(SourceItemViewModel? source) => source is null ? Task.CompletedTask : ScanSourceInternalAsync(source.Id);

    [RelayCommand]
    private async Task OpenSourceAsync(SourceItemViewModel? source)
    {
        if (source is null) return;
        try { await _folderPicker.OpenFolderAsync(source.Path); }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
    }

    [RelayCommand]
    private Task ScanAllAsync() => ScanSourceInternalAsync(null);

    [RelayCommand]
    private void CancelScan() => _scanCancellation?.Cancel();

    private async Task ScanSourceInternalAsync(long? sourceId)
    {
        if (IsBusy || _removingSource || _disposed) return;
        using var scan = new CancellationTokenSource();
        _scanCancellation = scan;
        IsBusy = true;
        ScanProgress = 0;
        ScanStatus = AppResources.Get("Scanning");
        var progress = new Progress<ScanProgress>(value =>
        {
            if (_disposed || _removingSource || !ReferenceEquals(_scanCancellation, scan)) return;
            ScanStatus = $"{AppResources.Get("Scanning")}  {value.Processed:N0} / {value.Discovered:N0}";
            ScanProgress = value.Discovered == 0 ? 0 : Math.Min(1, value.Processed / (double)value.Discovered);
        });
        try
        {
            if (sourceId is { } id) await _scanner.ScanSourceAsync(id, progress, scan.Token);
            else await _scanner.ScanAllAsync(progress, scan.Token);
            if (_removingSource || _disposed) return;
            await RefreshSourcesAsync();
            await LoadAssetsAsync(true);
            await LoadStatisticsAsync();
            await _watcher.RefreshAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { await ReportLibraryErrorAsync("ScanArchive", ex); }
        finally { _scanCancellation = null; IsBusy = false; ScanStatus = string.Empty; NotifyState(); }
    }

    [RelayCommand]
    private async Task NavigateAsync(NavigationItem? item)
    {
        if (item is null) return;
        ResetGallery();
        foreach (var navigation in NavigationItems) navigation.IsActive = navigation == item;
        CurrentSection = item.Section;
        _selectedFolder = null;
        _playlistId = null;
        SelectedMediaType = item.Section == MainSection.Music ? MediaType.Audio : null;
        if (item.Section == MainSection.Music) FilterSource = null;
        FilterArtist = FilterMusicAlbum = null;
        if (item.Section == MainSection.Map) await LoadMapAsync();
        else await LoadAssetsAsync(true);
        NotifyState();
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        CurrentSection = MainSection.Settings;
        ResetGallery();
        _selectedFolder = null;
        foreach (var navigation in NavigationItems) navigation.IsActive = false;
        await LoadStatisticsAsync();
        NotifyState();
    }

    [RelayCommand]
    private async Task SelectMediaTypeAsync(string? value)
    {
        SelectedMediaType = value switch { "photo" => MediaType.Photo, "video" => MediaType.Video, "audio" => MediaType.Audio, _ => null };
        await LoadAssetsAsync(true);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SelectFolderAsync(FolderItemViewModel? folder)
    {
        if (folder is null || _removingSource || !Sources.Any(source => source.Id == folder.SourceId)) return;
        _selectedFolder = folder;
        _playlistId = null;
        if (CurrentSection != MainSection.Archive) SelectedMediaType = null;
        FilterArtist = FilterMusicAlbum = null;
        foreach (var navigation in NavigationItems) navigation.IsActive = navigation.Section == MainSection.Archive;
        CurrentSection = MainSection.Archive;
        UpdateFolderSelection();
        NotifyState();
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private void ToggleFolder(FolderItemViewModel? folder)
    {
        if (folder is null || !folder.HasChildren) return;
        var source = Sources.FirstOrDefault(source => source.Id == folder.SourceId);
        if (source is null) return;
        folder.IsExpanded = !folder.IsExpanded;
        _folderExpansion[folder.Path] = folder.IsExpanded;
        RebuildFolderList(source);
    }

    [RelayCommand]
    private async Task ToggleViewAsync()
    {
        IsListView = !IsListView;
        RebuildGalleryRows();
        await _settings.SetAsync("ListView", IsListView);
    }

    [RelayCommand]
    private void ToggleFilter() => IsFilterVisible = !IsFilterVisible;

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (!_loadingPage && _hasNextPage && IsGallerySection && _loadedCards.Count > 0) await LoadAssetsAsync(false);
    }

    [RelayCommand]
    private async Task ApplyFiltersAsync()
    {
        if ((!string.IsNullOrWhiteSpace(FromDate) && ParseDate(FromDate) is null) ||
            (!string.IsNullOrWhiteSpace(ToDate) && ParseDate(ToDate) is null) ||
            (ParseDate(FromDate) is { } start && ParseDate(ToDate) is { } end && end < start))
        {
            await _interaction.ShowErrorAsync(AppResources.Get("InvalidDateRange"));
            return;
        }
        IsFilterVisible = false;
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task ClearFiltersAsync()
    {
        SelectedMediaType = CurrentSection == MainSection.Music ? MediaType.Audio : null;
        SelectedSort = SortOptions[0];
        FilterSource = null;
        FilterCamera = FilterArtist = FilterMusicAlbum = MinimumSize = MaximumMinutes = MinimumResolution = FromDate = ToDate = SelectedOrientation = null;
        await LoadAssetsAsync(true);
    }

    [RelayCommand]
    private async Task TagSelectionAsync()
    {
        var value = await _interaction.PromptAsync(AppResources.Get("Tags"), AppResources.Get("TagHelp"), AppResources.Get("Save"), AppResources.Get("Cancel"));
        if (string.IsNullOrWhiteSpace(value)) return;
        await _catalog.AddTagsAsync(SelectedIds(), value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        ClearSelection();
    }

    [RelayCommand]
    private async Task DescribeSelectionAsync()
    {
        var value = await _interaction.PromptAsync(AppResources.Get("Description"), AppResources.Get("Description"), AppResources.Get("Save"), AppResources.Get("Cancel"));
        if (value is null) return;
        await _catalog.UpdateDescriptionAsync(SelectedIds(), value);
        ClearSelection();
    }

    [RelayCommand]
    private async Task FindDuplicatesAsync()
    {
        DuplicateGroups.Clear();
        DuplicateStatus = AppResources.Get("FindDuplicates");
        IsBusy = true;
        try
        {
            var progress = new Progress<double>(value => DuplicateStatus = $"{AppResources.Get("FindDuplicates")} %{value:P0}");
            var groups = await _duplicates.FindDuplicatesAsync(progress);
            foreach (var group in groups)
                DuplicateGroups.Add(new DuplicateGroupViewModel($"{group.Files.Count} dosya · {FormatBytes(group.FileSize)}", group.Files.Select(x => x.FilePath).ToArray()));
            DuplicateStatus = groups.Count == 0 ? AppResources.Get("NoDuplicates") : $"{groups.Count} grup";
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        await _thumbnailService.ClearAsync();
        foreach (var card in _loadedCards) card.ThumbnailPath = null;
        await LoadAssetsAsync(true);
        await LoadStatisticsAsync();
    }

    [RelayCommand]
    private async Task BackupDatabaseAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (folder is null) return;
        if ((await _catalog.GetSourcesAsync()).Any(source => IsWithin(source.RootPath, folder)))
        {
            await _interaction.ShowErrorAsync(AppResources.Get("BackupOutsideSource"));
            return;
        }
        try { var result = await _backup.CreateBackupAsync(folder); await _interaction.ShowMessageAsync(AppResources.Get("Backup"), result); }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
    }

    [RelayCommand]
    private async Task RestoreDatabaseAsync()
    {
        var file = await _interaction.PickDatabaseFileAsync();
        if (file is null || !await _interaction.ConfirmAsync(AppResources.Get("Restore"), AppResources.Get("RestoreWarning"), AppResources.Get("Restore"), AppResources.Get("Cancel"))) return;
        if (IsBusy || _changingTrack) return;
        _restoringDatabase = IsBusy = true;
        try
        {
            await _watcher.StopAsync();
            ResetGallery();
            await _backup.RestoreBackupAsync(file);
            _playback.StopPlayback();
            _audioQueue = null;
            _currentTrack = null;
            CurrentTrackTitle = "—";
            CurrentTrackArtist = AppResources.Get("Music");
            CurrentTrackArtwork = null;
            await RefreshSourcesAsync();
            await LoadAssetsAsync(true);
            await LoadStatisticsAsync();
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
        finally
        {
            _restoringDatabase = IsBusy = false;
            if (AutomaticScanning && !_disposed) await _watcher.StartAsync();
        }
    }

    [RelayCommand]
    private Task TogglePlayPauseAsync() => ChangeTrackAsync(async token =>
    {
        if (_playback.CurrentPath is null)
        {
            _audioQueue ??= await CreateAudioQueueAsync(null, token);
            if (_currentTrack is not { } track || !await TryPlayTrackAsync(track.Id, token))
                await MoveTrackCoreAsync(1, wrap: true, token);
        }
        else if (_playback.IsPlaying) _playback.Pause();
        else _playback.ResumePlayback();
        UpdatePlayerState();
    }, resetFailures: true);

    [RelayCommand]
    private Task PreviousTrackAsync() => ChangeTrackAsync(token => MoveTrackCoreAsync(-1, wrap: true, token), resetFailures: true);

    [RelayCommand]
    private Task NextTrackAsync() => ChangeTrackAsync(token => MoveTrackCoreAsync(1, wrap: true, token), resetFailures: true);

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffle = !IsShuffle;
        _audioQueue?.SetShuffle(IsShuffle);
    }

    [RelayCommand]
    private void ToggleRepeat()
    {
        _playback.RepeatMode = _playback.RepeatMode switch { RepeatMode.None => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.None };
        RepeatText = _playback.RepeatMode switch { RepeatMode.One => "↻ 1", RepeatMode.All => "↻ •", _ => "↻" };
    }

    [RelayCommand]
    private void ToggleMute() => _playback.ToggleMute();

    public void SeekToSlider() => _playback.Seek(TimeSpan.FromSeconds(PlayerPositionSeconds));

    private async Task LoadAssetsAsync(bool reset)
    {
        if (_disposed || !IsGallerySection || (_loadingPage && !reset)) return;
        if (reset) ResetGallery();
        _loadingPage = true;
        var token = reset ? _galleryRequest.Replace() : _galleryRequest.Token;
        try
        {
            var query = _galleryQuery ?? CreateGalleryQuery();
            var page = query with { Skip = _loadedCards.Count, Take = PageSize };
            var assets = await Task.Run(() => _catalog.QueryAssetsAsync(page, token), token);
            if (!_galleryRequest.IsCurrent(token)) return;
            _galleryQuery = query;
            var newCards = assets.Select(asset => MakeCard(asset, token)).ToArray();
            _hasNextPage = newCards.Length == PageSize;
            _loadedCards.AddRange(newCards);
            RebuildGalleryRows(reset);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_galleryRequest.IsCurrent(token)) await ReportLibraryErrorAsync("LoadGallery", ex);
            else LogLibraryError("SupersededGallery", ex);
        }
        finally { if (_galleryRequest.IsCurrent(token)) { _loadingPage = false; NotifyState(); } }
    }

    private MediaQuery CreateGalleryQuery()
    {
        var sortKey = SelectedSort == AppResources.Get("Name") ? "name" : SelectedSort == AppResources.Get("Size") ? "size" : SelectedSort == AppResources.Get("Duration") ? "duration" : "date";
        return new MediaQuery(SearchText, IsMusicSection ? MediaType.Audio : SelectedMediaType,
            SourceId: _selectedFolder?.SourceId ?? FilterSource?.Id,
            SortBy: _playlistId is not null ? "playlist" : sortKey, Descending: sortKey != "name",
            FolderPath: _selectedFolder?.Path,
            MinimumFileSize: ParsePositive(MinimumSize, 1048576), MaximumDurationMilliseconds: ParsePositive(MaximumMinutes, 60000),
            MinimumWidth: (int?)ParsePositive(MinimumResolution, 1, 100000), Camera: FilterCamera,
            Orientation: SelectedOrientation == OrientationOptions[1] ? "landscape" : SelectedOrientation == OrientationOptions[2] ? "portrait" : null,
            FromUtc: ParseDate(FromDate), ToUtc: ParseDate(ToDate)?.AddDays(1).AddTicks(-1), PlaylistId: _playlistId,
            Artist: string.IsNullOrWhiteSpace(FilterArtist) ? null : FilterArtist, MusicAlbum: string.IsNullOrWhiteSpace(FilterMusicAlbum) ? null : FilterMusicAlbum);
    }

    private void ResetGallery()
    {
        _galleryRequest.Cancel();
        _galleryQuery = null;
        _loadingPage = false;
        _hasNextPage = false;
        _loadedCards.Clear();
        SelectedCount = 0;
        if (GalleryRows.Count > 0) GalleryRows = [];
    }

    private void RebuildGalleryRows(bool reset = true)
    {
        var rows = new List<GalleryRowViewModel>();
        var start = reset ? 0 : GalleryRows.Sum(row => row.Items.Count);
        if (IsListView || IsMusicSection)
        {
            foreach (var item in _loadedCards.Skip(start)) rows.Add(new GalleryRowViewModel([item], 74, true));
        }
        else
        {
            var targetRatio = Math.Clamp(_galleryWidth / ThumbnailSize, 2.2, 9);
            var row = new List<MediaCardViewModel>();
            var ratio = 0d;
            foreach (var item in _loadedCards.Skip(start))
            {
                row.Add(item); ratio += item.AspectRatio;
                if (ratio < targetRatio) continue;
                rows.Add(new GalleryRowViewModel(row.ToArray(), Math.Clamp((_galleryWidth - (row.Count - 1) * 6) / ratio, 100, ThumbnailSize)));
                row = []; ratio = 0;
            }
            if (row.Count > 0) rows.Add(new GalleryRowViewModel(row.ToArray(), Math.Min(ThumbnailSize, 220)));
        }
        if (reset) GalleryRows = new ObservableCollection<GalleryRowViewModel>(rows);
        else foreach (var row in rows) GalleryRows.Add(row);
        OnPropertyChanged(nameof(HasGalleryItems));
        OnPropertyChanged(nameof(ShowGallery));
        OnPropertyChanged(nameof(IsGalleryEmpty));
    }

    private async Task OpenCardAsync(MediaCardViewModel card)
    {
        if (card.IsUnavailable) { await _interaction.ShowErrorAsync(card.Asset.LastError ?? "Medya dosyası şu anda kullanılamıyor."); return; }
        try
        {
            if (card.IsAudio)
            {
                if (!_loadedCards.Contains(card)) return;
                await ChangeTrackAsync(async token =>
                {
                    var queue = await CreateAudioQueueAsync(card.Id, token);
                    if (queue is not null && await TryPlayTrackAsync(card.Id, token))
                    {
                        queue.SetShuffle(IsShuffle);
                        _audioQueue = queue;
                    }
                    else
                        await _interaction.ShowErrorAsync(AppResources.Get("PlaybackFailed"));
                }, resetFailures: true);
            }
            else
            {
                if (card.IsVideo && _currentTrack is { } track && _playback.CurrentPath == track.FilePath)
                    _playback.Pause();
                await _interaction.ShowMediaAsync(card.Asset);
            }
        }
        catch (Exception ex) { await _interaction.ShowErrorAsync(ex.Message); }
    }

    private async Task ChangeTrackAsync(Func<CancellationToken, Task> change, bool resetFailures = false)
    {
        if (_disposed || _changingTrack || _restoringDatabase) return;
        var token = _playbackLifetime.Token;
        _changingTrack = true;
        try
        {
            if (resetFailures) _failedTracks.Clear();
            await change(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { await ReportLibraryErrorAsync("MusicPlayback", ex); }
        finally { _changingTrack = false; }
    }

    private async Task<bool> TryPlayTrackAsync(long id, CancellationToken token)
    {
        var asset = await Task.Run(async () =>
        {
            var candidate = await _catalog.FindAssetAsync(id, token);
            return candidate is { MediaType: MediaType.Audio } && File.Exists(candidate.FilePath) ? candidate : null;
        }, token);
        token.ThrowIfCancellationRequested();
        if (asset is null) return false;
        try
        {
            _playback.PlaybackRate = 1;
            await _playback.PlayAsync(asset.FilePath, cancellationToken: token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogLibraryError("OpenMusicFile", ex);
            return false;
        }
        var card = MakeCard(asset, token);
        _currentTrack = card;
        CurrentTrackTitle = card.DisplayTitle;
        CurrentTrackArtist = asset.MusicDetails?.Artist ?? AppResources.Get("Music");
        CurrentTrackArtwork = card.ThumbnailPath;
        _ = LoadPlayerArtworkAsync(card);
        UpdatePlayerState();
        return true;
    }

    private async Task LoadPlayerArtworkAsync(MediaCardViewModel card)
    {
        if (card.LoadThumbnail is not { } load) return;
        await load();
        if (!_disposed && ReferenceEquals(_currentTrack, card)) CurrentTrackArtwork = card.ThumbnailPath;
    }

    private async Task<MusicPlaybackOrder?> CreateAudioQueueAsync(long? selectedId, CancellationToken token)
    {
        var gallery = _galleryQuery;
        var query = gallery is { MediaType: null or MediaType.Audio }
            ? gallery : new MediaQuery(SortBy: "name", Descending: false);
        var ids = await Task.Run(() => _catalog.QueryAudioQueueAsync(query, token), token);
        token.ThrowIfCancellationRequested();
        var queue = new MusicPlaybackOrder(ids);
        if (queue.Count == 0 || (selectedId is { } id && !queue.Select(id))) return null;
        queue.SetShuffle(IsShuffle);
        return queue;
    }

    private async Task MoveTrackCoreAsync(int direction, bool wrap, CancellationToken token)
    {
        _audioQueue ??= await CreateAudioQueueAsync(null, token);
        if (_audioQueue is not { } queue) return;
        for (var attempt = 0; attempt < queue.Count; attempt++)
        {
            if (queue.Move(direction, wrap) is not { } id) break;
            if (_failedTracks.Contains(id)) continue;
            if (await TryPlayTrackAsync(id, token)) return;
            _failedTracks.Add(id);
        }
        if (_playback.CurrentPath is not null) _playback.StopPlayback();
    }

    private async Task RefreshSourcesAsync()
    {
        var refresh = ++_sourceRefresh;
        var tree = await Task.Run(() => _catalog.GetSourceTreeAsync());
        if (_disposed || refresh != _sourceRefresh) return;
        var previousFilterId = FilterSource?.Id;
        if (_selectedFolder is { } selected && !tree.Any(source => source.SourceId == selected.SourceId &&
            (PathsEqual(source.FullPath, selected.Path) || ContainsFolder(source.Folders, selected.Path))))
            _selectedFolder = null;
        var sources = tree.Select(source =>
        {
            var root = CreateFolder(source.SourceId, source.Name, source.FullPath, source.Folders, 0);
            var item = new SourceItemViewModel { Id = source.SourceId, Name = source.Name, Path = source.FullPath, IsAvailable = source.IsAvailable, RootFolder = root };
            RebuildFolderList(item);
            return item;
        }).ToArray();
        Sources = sources;
        FilterSource = sources.FirstOrDefault(source => source.Id == previousFilterId);
        NotifyState();
    }

    private static bool ContainsFolder(IEnumerable<FolderTreeNode> tree, string path) =>
        tree.Any(node => PathsEqual(node.FullPath, path) || ContainsFolder(node.Children, path));

    private void RebuildFolderList(SourceItemViewModel source)
    {
        var rows = new List<FolderItemViewModel>();
        if (source.RootFolder.IsExpanded)
            AddFolders(source.Id, source.RootFolder.Children, 1, rows);
        source.VisibleChildren = rows;
    }

    private void AddFolders(long sourceId, IReadOnlyList<FolderTreeNode> folders, int depth, List<FolderItemViewModel> rows)
    {
        foreach (var folder in folders)
        {
            var item = CreateFolder(sourceId, folder.Name, folder.FullPath, folder.Children, depth);
            rows.Add(item);
            if (item.IsExpanded) AddFolders(sourceId, item.Children, depth + 1, rows);
        }
    }

    private FolderItemViewModel CreateFolder(long sourceId, string name, string path, IReadOnlyList<FolderTreeNode> children, int depth) =>
        new() { SourceId = sourceId, Name = name, Path = path, Depth = depth, Children = children,
            IsExpanded = _folderExpansion.GetValueOrDefault(path, depth == 0), IsSelected = IsSelectedFolder(sourceId, path) };

    private static bool PathsEqual(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    private bool IsSelectedFolder(long sourceId, string path) =>
        _selectedFolder is { } selected && selected.SourceId == sourceId && PathsEqual(selected.Path, path);

    private void UpdateFolderSelection()
    {
        foreach (var source in Sources)
        {
            source.RootFolder.IsSelected = IsSelectedFolder(source.Id, source.Path);
            foreach (var folder in source.VisibleChildren) folder.IsSelected = IsSelectedFolder(folder.SourceId, folder.Path);
        }
    }

    private async Task LoadMapAsync()
    {
        MapPoints.Clear();
        var skip = 0;
        while (true)
        {
            var assets = await _catalog.QueryAssetsAsync(new MediaQuery(Skip: skip, Take: 1000, HasCoordinates: true));
            foreach (var asset in assets.Where(x => x.Latitude is >= -90 and <= 90 && x.Longitude is >= -180 and <= 180))
                MapPoints.Add(new MapPointViewModel(asset.Id, asset.FileName, asset.Latitude!.Value, asset.Longitude!.Value));
            if (assets.Count < 1000 || skip >= 99_000) break;
            skip += assets.Count;
        }
        OnPropertyChanged(nameof(HasMapPoints));
    }

    private async Task LoadStatisticsAsync()
    {
        if (!_initialized) return;
        var stats = await _catalog.GetStatisticsAsync();
        StatisticsText = $"{stats.AssetCount:N0} medya · {stats.PhotoCount:N0} fotoğraf · {stats.VideoCount:N0} video · {stats.AudioCount:N0} müzik · {FormatBytes(stats.TotalBytes)}";
        CacheSizeText = FormatBytes(stats.ThumbnailBytes);
    }

    private void SelectionChanged(MediaCardViewModel _) { SelectedCount = _loadedCards.Count(x => x.IsSelected); OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(SelectionText)); }
    private long[] SelectedIds() => _loadedCards.Where(x => x.IsSelected).Select(x => x.Id).ToArray();
    private void ClearSelection() { foreach (var card in _loadedCards) card.IsSelected = false; SelectedCount = 0; OnPropertyChanged(nameof(HasSelection)); }

    private void StartPlayerTimer()
    {
        if (_disposed || _playerTimer is not null || _dispatcher is null) return;
        _playerTimer = _dispatcher.CreateTimer();
        _playerTimer.Interval = TimeSpan.FromMilliseconds(500);
        _playerTimer.Tick += PlayerTimerTick;
        _playerTimer.Start();
    }

    private void PlaybackStateChanged(object? sender, EventArgs e) => DispatchToPage(UpdatePlayerState);
    private void PlayerTimerTick(object? sender, EventArgs e) => UpdatePlayerState();

    private void UpdatePlayerState()
    {
        if (_disposed) return;
        IsPlaying = _playback.IsPlaying;
        var position = _playback.Position;
        var duration = _playback.Duration;
        PlayerPositionSeconds = Math.Max(0, position.TotalSeconds);
        PlayerDurationSeconds = Math.Max(1, duration.TotalSeconds);
        PlayerPositionText = FormatTime(position);
        PlayerDurationText = FormatTime(duration);
        OnPropertyChanged(nameof(PlayPauseIcon));
    }

    partial void OnVolumeChanged(double value)
    {
        _playback.Volume = value;
        if (!_settingUp) _ = _settings.SetAsync("Volume", value);
    }

    partial void OnThumbnailSizeChanged(double value)
    {
        if (_settingUp) return;
        RebuildGalleryRows();
        _ = _settings.SetAsync("ThumbnailSize", value);
    }


    partial void OnSearchTextChanged(string value)
    {
        _searchCancellation?.Cancel(); _searchCancellation?.Dispose(); _searchCancellation = new CancellationTokenSource();
        var token = _searchCancellation.Token;
        _ = DebounceSearchAsync(token);
    }

    private async Task DebounceSearchAsync(CancellationToken cancellationToken)
    {
        try { await Task.Delay(350, cancellationToken); await LoadAssetsAsync(true); }
        catch (OperationCanceledException) { }
    }

    partial void OnSelectedThemeChanged(string value)
    {
        if (_settingUp) return;
        var preference = value == AppResources.Get("Light") ? AppThemePreference.Light : value == AppResources.Get("System") ? AppThemePreference.System : AppThemePreference.Dark;
        ApplyTheme(preference);
        _ = _settings.SetAsync("Theme", preference);
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        if (_settingUp) return;
        var culture = value == "English" ? "en-US" : "tr-TR";
        _ = _settings.SetAsync("Language", culture).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => _interaction.ApplyCulture(culture)), TaskScheduler.Default);
    }

    partial void OnAutomaticScanningChanged(bool value)
    {
        if (_settingUp) return;
        _automaticScanUpdate = ApplyAutomaticScanningAsync(_automaticScanUpdate, value);
    }

    private async Task ApplyAutomaticScanningAsync(Task previous, bool enabled)
    {
        await previous;
        if (_disposed || AutomaticScanning != enabled) return;
        try
        {
            if (!enabled) await _watcher.StopAsync();
            else if (!_restoringDatabase) await _watcher.StartAsync();
            if (!_disposed) await _settings.SetAsync("AutomaticScanning", enabled);
        }
        catch (Exception ex) { await ReportLibraryErrorAsync("AutomaticScanning", ex); }
    }

    partial void OnResumePlaybackChanged(bool value) { if (!_settingUp) _ = _settings.SetAsync("ResumePlayback", value); }

    private void ApplyTheme(AppThemePreference preference) => _interaction.ApplyTheme(preference switch { AppThemePreference.Light => AppTheme.Light, AppThemePreference.System => AppTheme.Unspecified, _ => AppTheme.Dark });

    private void NotifyTitle() { OnPropertyChanged(nameof(PageTitle)); OnPropertyChanged(nameof(Breadcrumb)); }
    private void NotifyState()
    {
        OnPropertyChanged(nameof(HasSources)); OnPropertyChanged(nameof(IsEmptyLibrary)); OnPropertyChanged(nameof(HasGalleryItems));
        OnPropertyChanged(nameof(IsGalleryEmpty)); OnPropertyChanged(nameof(IsGallerySection));
        OnPropertyChanged(nameof(IsMapSection)); OnPropertyChanged(nameof(IsSettingsSection)); OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsMusicSection));
        OnPropertyChanged(nameof(ShowGallery));
        OnPropertyChanged(nameof(IsAllTab)); OnPropertyChanged(nameof(IsPhotoTab)); OnPropertyChanged(nameof(IsVideoTab)); OnPropertyChanged(nameof(IsAudioTab));
        NotifyTitle();
    }

    private static string FormatTime(TimeSpan value) => value.TotalHours >= 1 ? value.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : value.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    private static string FormatBytes(long value)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)value; var index = 0;
        while (size >= 1024 && index < units.Length - 1) { size /= 1024; index++; }
        return $"{size:0.#} {units[index]}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _playback.StateChanged -= PlaybackStateChanged;
        _playback.PlaybackEnded -= PlaybackEnded;
        _playback.PlaybackFailed -= PlaybackFailed;
        _watcher.LibraryChanged -= WatcherLibraryChanged;
        if (_playerTimer is not null)
        {
            _playerTimer.Stop();
            _playerTimer.Tick -= PlayerTimerTick;
        }
        _scanCancellation?.Cancel();
        _playbackLifetime.Cancel();
        _playbackLifetime.Dispose();
        _galleryRequest.Dispose();
        _searchCancellation?.Cancel(); _searchCancellation?.Dispose();
    }

    private void DispatchToPage(Action action)
    {
        if (_disposed) return;
        _dispatcher?.Dispatch(() => { if (!_disposed) action(); });
    }
}
