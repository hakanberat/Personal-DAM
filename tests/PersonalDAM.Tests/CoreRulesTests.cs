using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;
using PersonalDAM.Core.Services;

namespace PersonalDAM.Tests;

public sealed class CoreRulesTests
{
    [Theory]
    [InlineData("2020/3/photo.jpg", 2020, 3)]
    [InlineData("2021/03/video.mp4", 2021, 3)]
    [InlineData("2019/12 - Aralık/photo.jpg", 2019, 12)]
    [InlineData("..archive/2020/03/photo.jpg", 2020, 3)]
    public void FolderDateParserRecognizesNumericYearAndMonth(string path, int year, int month)
    {
        var root = Path.Combine(Path.GetTempPath(), "Archive");
        var result = FolderDateParser.Parse(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)), root);
        Assert.Equal(year, result.Year);
        Assert.Equal(month, result.Month);
        Assert.Equal(DatePrecision.Month, result.Precision);
        Assert.Null(result.Instant);
    }

    [Fact]
    public void FolderDateParserPreservesPartialYearWithoutInventingDay()
    {
        var root = Path.Combine(Path.GetTempPath(), "Archive");
        var result = FolderDateParser.Parse(Path.Combine(root, "2020", "photo.jpg"), root);
        Assert.Equal(2020, result.Year);
        Assert.Null(result.Month);
        Assert.Null(result.Instant);
        Assert.Equal(DatePrecision.Year, result.Precision);
    }

    [Fact]
    public void FolderDateParserRejectsSiblingDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "Archive");
        var result = FolderDateParser.Parse(Path.Combine(root + "-sibling", "2020", "03", "photo.jpg"), root);
        Assert.Equal(DatePrecision.Unknown, result.Precision);
    }

    [Fact]
    public void DateResolverPrefersCaptureThenFolderThenFilesystem()
    {
        var capture = new DateTimeOffset(2018, 6, 12, 14, 30, 0, TimeSpan.Zero);
        var folder = new PartialMediaDate(null, 2020, 3, DatePrecision.Month, "folder");
        var result = MediaDateResolver.Resolve(null, capture, null, folder, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Equal(capture, result.Instant);
        Assert.Equal("capture", result.Source);

        result = MediaDateResolver.Resolve(null, null, null, folder, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Equal(DatePrecision.Month, result.Precision);
        Assert.Equal(2020, result.Year);
        Assert.Null(result.Instant);
    }

    [Theory]
    [InlineData("photo.JPG", MediaType.Photo)]
    [InlineData("raw.NEF", MediaType.Photo)]
    [InlineData("legacy.M2TS", MediaType.Video)]
    [InlineData("music.FLAC", MediaType.Audio)]
    [InlineData("notes.txt", MediaType.Unknown)]
    public void MediaClassifierDetectsSupportedTypes(string path, MediaType expected) => Assert.Equal(expected, MediaClassifier.Classify(path));
}
