using System.Diagnostics;
using System.Text;
using PersonalDAM.Core.Models;
using PersonalDAM.Infrastructure.Media;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Xunit.Abstractions;

namespace PersonalDAM.Tests;

public sealed class WindowsMediaTests(ITestOutputHelper output)
{
    [Fact]
    public async Task NativePhotoAndThumbnailUseTheOriginalReadOnly()
    {
        await using var environment = await TestEnvironment.CreateAsync(useNativeMetadata: true);
        var image = await CreateBitmapAsync(environment.SourceRoot);
        var content = await File.ReadAllBytesAsync(image);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var asset = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery()));
        Assert.Equal(48, asset.Width);
        Assert.Equal(24, asset.Height);
        var thumbnail = await environment.Thumbnails.GetOrCreateAsync(asset);
        Assert.NotNull(thumbnail);
        Assert.StartsWith(environment.Thumbnails.CacheRoot, thumbnail, StringComparison.OrdinalIgnoreCase);
        Assert.True(new FileInfo(thumbnail).Length > 0);
        Assert.Equal(content, await File.ReadAllBytesAsync(image));
    }

    [Fact]
    public async Task NativeVideoOpensAQuietTestClipAndReportsDuration()
    {
        await using var environment = await TestEnvironment.CreateAsync(useNativeMetadata: true);
        var image = await CreateBitmapAsync(environment.SourceRoot);
        var still = await StorageFile.GetFileFromPathAsync(image);
        var outputFolder = await StorageFolder.GetFolderFromPathAsync(environment.SourceRoot);
        var clip = await outputFolder.CreateFileAsync("fixture.mp4", CreationCollisionOption.FailIfExists);
        var composition = new MediaComposition();
        composition.Clips.Add(await MediaClip.CreateFromImageFileAsync(still, TimeSpan.FromSeconds(2)));
        var result = await composition.RenderToFileAsync(clip, MediaTrimmingPreference.Precise, MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Vga));
        Assert.Equal(TranscodeFailureReason.None, result);
        await VerifyPlaybackAsync(clip.Path);
    }

    [Fact]
    public async Task NativeAudioOpensASilentWaveFixtureAndReleasesIt()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var path = Path.Combine(environment.SourceRoot, "silence.wav");
        using (var stream = File.Create(path))
        using (var wave = new BinaryWriter(stream, Encoding.ASCII))
        {
            const int sampleRate = 16000, bytes = sampleRate * 2 * 2;
            wave.Write("RIFF"u8); wave.Write(36 + bytes); wave.Write("WAVEfmt "u8);
            wave.Write(16); wave.Write((short)1); wave.Write((short)1); wave.Write(sampleRate);
            wave.Write(sampleRate * 2); wave.Write((short)2); wave.Write((short)16);
            wave.Write("data"u8); wave.Write(bytes); wave.Write(new byte[bytes]);
        }
        await VerifyPlaybackAsync(path);
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.True(exclusive.Length > 0);
    }

    [Fact]
    public async Task CatalogScanAndPageMeasureAnIsolatedCollection()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        const int count = 3000;
        var year = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "2024", "03")).FullName;
        for (var index = 0; index < count; index++)
            await File.WriteAllBytesAsync(Path.Combine(year, $"{index:D4}.jpg"), [1, 2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        using var process = Process.GetCurrentProcess();
        var initial = process.WorkingSet64;
        var time = Stopwatch.StartNew();
        var scan = await environment.Scanner.ScanSourceAsync(source.Id);
        var first = time.ElapsedMilliseconds;
        time.Restart();
        var repeat = await environment.Scanner.ScanSourceAsync(source.Id);
        var incremental = time.ElapsedMilliseconds;
        time.Restart();
        var page = await environment.Catalog.QueryAssetsAsync(new MediaQuery(FolderPath: year, Take: 120));
        process.Refresh();
        output.WriteLine($"Files={count}; initialScanMs={first}; incrementalScanMs={incremental}; pageMs={time.ElapsedMilliseconds}; workingSetDeltaBytes={process.WorkingSet64 - initial}");
        Assert.Equal(count, scan.Added);
        Assert.Equal(count, repeat.Skipped);
        Assert.Equal(120, page.Count);
    }

    private static async Task VerifyPlaybackAsync(string path)
    {
        await using var playback = new WindowsMediaPlaybackService { Volume = 0 };
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        playback.NativePlayer.MediaOpened += (_, _) => opened.TrySetResult();
        playback.NativePlayer.MediaFailed += (_, args) => opened.TrySetException(new InvalidDataException(
            $"Windows MediaPlayer rejected the isolated fixture: {args.Error}; HRESULT=0x{args.ExtendedErrorCode?.HResult:X8}; {args.ErrorMessage}", args.ExtendedErrorCode));
        await playback.PlayAsync(path);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(playback.Duration > TimeSpan.Zero);
        playback.Pause();
        playback.Seek(TimeSpan.FromMilliseconds(300));
        playback.ResumePlayback();
        playback.StopPlayback();
        Assert.Null(playback.CurrentPath);
    }

    private static async Task<string> CreateBitmapAsync(string directory)
    {
        var path = Path.Combine(directory, "fixture.bmp");
        const int width = 48, height = 24, size = width * height * 3;
        using var data = new MemoryStream();
        using (var bitmap = new BinaryWriter(data, Encoding.ASCII, leaveOpen: true))
        {
            bitmap.Write("BM"u8); bitmap.Write(54 + size); bitmap.Write(0); bitmap.Write(54);
            bitmap.Write(40); bitmap.Write(width); bitmap.Write(height); bitmap.Write((short)1); bitmap.Write((short)24);
            bitmap.Write(0); bitmap.Write(size); bitmap.Write(0); bitmap.Write(0); bitmap.Write(0); bitmap.Write(0);
            bitmap.Write(new byte[size]);
        }
        await File.WriteAllBytesAsync(path, data.ToArray());
        return path;
    }
}
