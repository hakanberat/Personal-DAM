using PersonalDAM.Core.Enums;

namespace PersonalDAM.Core.Services;

public static class MediaClassifier
{
    private static readonly HashSet<string> PhotoExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic", ".heif", ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf" };
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".mp4", ".mov", ".avi", ".mkv", ".mpeg", ".mpg", ".mts", ".m2ts", ".webm", ".wmv", ".3gp", ".dv" };
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma" };

    public static MediaType Classify(string path)
    {
        var extension = Path.GetExtension(path);
        if (PhotoExtensions.Contains(extension)) return MediaType.Photo;
        if (VideoExtensions.Contains(extension)) return MediaType.Video;
        if (AudioExtensions.Contains(extension)) return MediaType.Audio;
        return MediaType.Unknown;
    }

    public static bool IsSupportedMediaPath(string path) => Classify(path) != MediaType.Unknown;
}
