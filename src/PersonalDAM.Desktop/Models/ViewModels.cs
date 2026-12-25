using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Desktop.Models;

public enum MainSection { Archive, Map, Music, Settings }

public sealed partial class NavigationItem(MainSection section, string title, string icon) : ObservableObject
{
    public MainSection Section { get; } = section;
    public string Title { get; } = title;
    public string Icon { get; } = icon;
    [ObservableProperty] public partial bool IsActive { get; set; }
}

public sealed partial class MediaCardViewModel : ObservableObject
{
    private readonly Func<MediaCardViewModel, Task> _open;
    private readonly Action<MediaCardViewModel> _selectionChanged;

    public MediaCardViewModel(MediaAsset asset, Func<MediaCardViewModel, Task> open,
        Action<MediaCardViewModel> selectionChanged)
    {
        Asset = asset;
        _open = open;
        _selectionChanged = selectionChanged;
        ThumbnailPath = asset.ThumbnailPath;
        OpenCommand = new AsyncRelayCommand(() => _open(this));
    }

    public MediaAsset Asset { get; }
    public long Id => Asset.Id;
    public string FileName => Asset.FileName;
    public string FilePath => Asset.FilePath;
    public MediaType MediaType => Asset.MediaType;
    public double AspectRatio => Math.Clamp(Asset.Width is > 0 && Asset.Height is > 0 ? (double)Asset.Width.Value / Asset.Height.Value :
        Asset.MediaType == MediaType.Video ? 16d / 9d : 4d / 3d, .72, 2.4);
    public string DurationText => Asset.DurationMilliseconds is > 0 ? TimeSpan.FromMilliseconds(Asset.DurationMilliseconds.Value).ToString(Asset.DurationMilliseconds >= 3_600_000 ? @"h\:mm\:ss" : @"m\:ss", System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
    public bool IsVideo => MediaType == MediaType.Video;
    public bool IsAudio => MediaType == MediaType.Audio;
    public string DisplayTitle => IsAudio && Asset.MusicDetails?.Title is { Length: > 0 } title ? title : FileName;
    public string TrackSubtitle => string.Join("  ·  ", new[] { Asset.MusicDetails?.Artist, DurationText }.Where(text => !string.IsNullOrWhiteSpace(text)));
    public bool IsUnavailable => Asset.Availability != MediaAvailability.Available;
    public IAsyncRelayCommand OpenCommand { get; }
    public Func<Task>? LoadThumbnail { get; init; }

    [ObservableProperty] public partial string? ThumbnailPath { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _selectionChanged(this);
}

public sealed record GalleryRowViewModel(IReadOnlyList<MediaCardViewModel> Items, double Height, bool IsList = false);

public sealed partial class SourceItemViewModel : ObservableObject
{
    public required long Id { get; init; }
    public required string Name { get; init; }
    public required string Path { get; init; }
    [ObservableProperty] public partial bool IsAvailable { get; set; }
    public required FolderItemViewModel RootFolder { get; init; }
    [ObservableProperty] public partial IReadOnlyList<FolderItemViewModel> VisibleChildren { get; set; } = [];
}

public sealed partial class FolderItemViewModel : ObservableObject
{
    public required long SourceId { get; init; }
    public required string Name { get; init; }
    public required string Path { get; init; }
    public required int Depth { get; init; }
    public required IReadOnlyList<FolderTreeNode> Children { get; init; }
    public bool HasChildren => Children.Count > 0;
    public Thickness Indent => new(Math.Min(Depth, 8) * 18, 0, 0, 0);
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed record DuplicateFileViewModel(long Id, string Path, string SizeText);
public sealed record DuplicateGroupViewModel(string Title, IReadOnlyList<DuplicateFileViewModel> Files);
public sealed record MapPointViewModel(long Id, string FileName, double Latitude, double Longitude, string? ThumbnailPath)
{
    public string Coordinates => FormattableString.Invariant($"{Latitude:0.######}, {Longitude:0.######}");
}
