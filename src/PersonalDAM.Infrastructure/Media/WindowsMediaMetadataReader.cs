using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Core.Models;
using Windows.Storage;

namespace PersonalDAM.Infrastructure.Media;

public sealed class WindowsMediaMetadataReader : IMediaMetadataReader
{
    public async Task<MediaMetadataSnapshot> ReadAsync(string path, MediaType mediaType, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            cancellationToken.ThrowIfCancellationRequested();
            return mediaType switch
            {
                MediaType.Photo => await ReadPhotoAsync(file, cancellationToken),
                MediaType.Video => await ReadVideoAsync(file, cancellationToken),
                MediaType.Audio => await ReadAudioAsync(file, cancellationToken),
                _ => Empty("Desteklenmeyen medya türü")
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or FileNotFoundException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return Empty(ex.Message);
        }
    }

    private static async Task<MediaMetadataSnapshot> ReadPhotoAsync(StorageFile file, CancellationToken cancellationToken)
    {
        var properties = await file.Properties.GetImagePropertiesAsync();
        cancellationToken.ThrowIfCancellationRequested();
        DateTimeOffset? date = properties.DateTaken == default ? null : properties.DateTaken.ToUniversalTime();
        return new(date, checked((int)properties.Width), checked((int)properties.Height), null, null,
            string.Join(' ', new[] { properties.CameraManufacturer, properties.CameraModel }.Where(x => !string.IsNullOrWhiteSpace(x))),
            properties.Latitude, properties.Longitude, properties.Title, null, null, null, null, null);
    }

    private static async Task<MediaMetadataSnapshot> ReadVideoAsync(StorageFile file, CancellationToken cancellationToken)
    {
        var properties = await file.Properties.GetVideoPropertiesAsync();
        var extra = await file.Properties.RetrievePropertiesAsync(["System.Media.DateEncoded", "System.Video.FrameRate"]);
        cancellationToken.ThrowIfCancellationRequested();
        var date = TryDate(extra, "System.Media.DateEncoded");
        double? frameRate = TryNumber(extra, "System.Video.FrameRate");
        if (frameRate > 1000) frameRate /= 1000d;
        return new(null, checked((int)properties.Width), checked((int)properties.Height), (long)properties.Duration.TotalMilliseconds,
            frameRate, null, properties.Latitude, properties.Longitude, properties.Title, null, null, null, null,
            properties.Year == 0 ? null : checked((int)properties.Year), MetadataDateUtc: date);
    }

    private static async Task<MediaMetadataSnapshot> ReadAudioAsync(StorageFile file, CancellationToken cancellationToken)
    {
        var properties = await file.Properties.GetMusicPropertiesAsync();
        cancellationToken.ThrowIfCancellationRequested();
        return new(null, null, null, (long)properties.Duration.TotalMilliseconds, null, null, null, null,
            properties.Title, properties.Artist, properties.Album, properties.Genre.FirstOrDefault(),
            properties.TrackNumber == 0 ? null : checked((int)properties.TrackNumber),
            properties.Year == 0 ? null : checked((int)properties.Year));
    }

    private static DateTimeOffset? TryDate(IDictionary<string, object> values, string key)
    {
        if (!values.TryGetValue(key, out var value)) return null;
        return value switch
        {
            DateTimeOffset date => date == default ? null : date.ToUniversalTime(),
            DateTime date => new DateTimeOffset(date).ToUniversalTime(),
            _ => null
        };
    }

    private static double? TryNumber(IDictionary<string, object> values, string key)
    {
        if (!values.TryGetValue(key, out var value)) return null;
        return value switch { uint number => number, int number => number, ulong number => number, double number => number, _ => null };
    }

    private static MediaMetadataSnapshot Empty(string error) => new(null, null, null, null, null, null, null, null, null, null, null, null, null, null, error);
}
