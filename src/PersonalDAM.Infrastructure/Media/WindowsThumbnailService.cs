using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Infrastructure.Storage;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace PersonalDAM.Infrastructure.Media;

public sealed class WindowsThumbnailService(AppPaths paths, IApplicationSettingsService settings, ILogger<WindowsThumbnailService> logger) : IThumbnailService
{
    private static readonly Action<ILogger, Exception?> ThumbnailFailed = LoggerMessage.Define(LogLevel.Warning,
        new EventId(1110, nameof(ThumbnailFailed)), "Unable to generate cached thumbnail");
    public string CacheRoot => paths.ThumbnailDirectory;

    public async Task<string?> GetOrCreateAsync(MediaAsset asset, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(asset.FilePath)) return null;
        paths.EnsureDirectories();
        var size = Math.Clamp(await settings.GetAsync("ThumbnailQuality", 640, cancellationToken), 320, 1024);
        var keyBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{asset.FilePath.ToUpperInvariant()}|{asset.FileModifiedUtc.UtcTicks}|{size}"));
        var key = Convert.ToHexString(keyBytes).ToLowerInvariant();
        var destination = Path.Combine(CacheRoot, $"{key}.jpg");
        if (File.Exists(destination)) return destination;

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(asset.FilePath);
            var mode = asset.MediaType == MediaType.Video ? ThumbnailMode.VideosView :
                asset.MediaType == MediaType.Audio ? ThumbnailMode.MusicView : ThumbnailMode.PicturesView;
            using var thumbnail = await file.GetThumbnailAsync(mode, (uint)size, ThumbnailOptions.ResizeThumbnail);
            cancellationToken.ThrowIfCancellationRequested();
            if (thumbnail is null || thumbnail.Size == 0 || thumbnail.Type != ThumbnailType.Image) return null;
            if (thumbnail.Size > 32 * 1024 * 1024) return null;

            using var reader = new DataReader(thumbnail.GetInputStreamAt(0));
            await reader.LoadAsync(checked((uint)thumbnail.Size));
            var bytes = new byte[checked((int)thumbnail.Size)];
            reader.ReadBytes(bytes);
            await WriteCacheAsync(destination, bytes, cancellationToken);
            return destination;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or FileNotFoundException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            ThumbnailFailed(logger, ex);
            return null;
        }
    }

    private async Task WriteCacheAsync(string destination, byte[] bytes, CancellationToken token)
    {
        var staging = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(staging, bytes, token);
            token.ThrowIfCancellationRequested();
            try { File.Move(staging, destination); }
            catch (IOException) when (File.Exists(destination)) { /* Another request published the complete image. */ }
        }
        finally
        {
            try { File.Delete(staging); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ThumbnailFailed(logger, ex); }
        }
    }

    public Task<long> GetCacheSizeAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(CacheRoot)) return Task.FromResult(0L);
        long total = 0;
        foreach (var file in Directory.EnumerateFiles(CacheRoot, "*.jpg", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { total += new FileInfo(file).Length; } catch (IOException) { }
        }
        return Task.FromResult(total);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(CacheRoot)) return Task.CompletedTask;
        foreach (var file in Directory.EnumerateFiles(CacheRoot, "*.jpg", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length != 64 || !name.All(Uri.IsHexDigit)) continue;
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return Task.CompletedTask;
    }
}
