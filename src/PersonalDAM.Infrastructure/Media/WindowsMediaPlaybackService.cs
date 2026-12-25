using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;

namespace PersonalDAM.Infrastructure.Media;

public sealed class WindowsMediaPlaybackService : IMediaPlaybackService
{
    private readonly MediaPlayer _player = new() { AutoPlay = false };
    private bool _disposed;
    private TimeSpan? _startPosition;

    public WindowsMediaPlaybackService()
    {
        _player.MediaOpened += (_, _) =>
        {
            if (_startPosition is { } position) Seek(position);
            _startPosition = null;
            StateChanged?.Invoke(this, EventArgs.Empty);
        };
        _player.MediaEnded += (_, _) => PlaybackEnded?.Invoke(this, EventArgs.Empty);
        _player.MediaFailed += (_, _) => PlaybackFailed?.Invoke(this, EventArgs.Empty);
        _player.PlaybackSession.PlaybackStateChanged += (_, _) => StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? StateChanged;
    public event EventHandler? PlaybackEnded;
    public event EventHandler? PlaybackFailed;
    public MediaPlayer NativePlayer => _player;
    public bool IsPlaying => _player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
    public bool IsMuted => _player.IsMuted;
    public double Volume { get => _player.Volume; set => _player.Volume = Math.Clamp(value, 0, 1); }
    public double PlaybackRate { get => _player.PlaybackSession.PlaybackRate; set => _player.PlaybackSession.PlaybackRate = Math.Clamp(value, 0.25, 4); }
    public TimeSpan Position => _player.PlaybackSession.Position;
    public TimeSpan Duration => _player.PlaybackSession.NaturalDuration;
    public string? CurrentPath { get; private set; }
    public RepeatMode RepeatMode { get; set; }
    public bool Shuffle { get; set; }

    public async Task PlayAsync(string path, TimeSpan? startPosition = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(path)) throw new FileNotFoundException("Medya dosyası bulunamadı.", path);
        var file = await StorageFile.GetFileFromPathAsync(path);
        cancellationToken.ThrowIfCancellationRequested();
        _player.Pause();
        var previous = _player.Source as MediaPlaybackItem;
        var source = MediaSource.CreateFromStorageFile(file);
        if (Core.Services.MediaClassifier.Classify(path) == MediaType.Video)
        {
            foreach (var extension in new[] { ".srt", ".vtt" })
            {
                var subtitles = Path.ChangeExtension(path, extension);
                if (File.Exists(subtitles))
                    source.ExternalTimedTextSources.Add(TimedTextSource.CreateFromUri(new Uri(subtitles)));
            }
        }
        CurrentPath = path;
        _startPosition = startPosition;
        _player.Source = new MediaPlaybackItem(source);
        previous?.Source.Dispose();
        _player.Play();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Pause() => _player.Pause();
    public void ResumePlayback() => _player.Play();
    public void StopPlayback()
    {
        _player.Pause();
        var previous = _player.Source as MediaPlaybackItem;
        _player.Source = null;
        _startPosition = null;
        previous?.Source.Dispose();
        CurrentPath = null;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
    public void Seek(TimeSpan position)
    {
        var session = _player.PlaybackSession;
        if (session.CanSeek) session.Position = position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
    }
    public void ToggleMute() { _player.IsMuted = !_player.IsMuted; StateChanged?.Invoke(this, EventArgs.Empty); }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        StateChanged = null;
        PlaybackEnded = null;
        PlaybackFailed = null;
        StopPlayback();
        _player.Dispose();
        return ValueTask.CompletedTask;
    }
}
