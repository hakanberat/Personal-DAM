using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Core.Services;

public static class MediaDateResolver
{
    public static PartialMediaDate Resolve(PartialMediaDate? userOverride, DateTimeOffset? originalCaptureDate,
        DateTimeOffset? metadataDate, PartialMediaDate folderDate, DateTimeOffset? fileCreated, DateTimeOffset? fileModified)
    {
        if (userOverride is { Precision: not DatePrecision.Unknown } value) return value with { Source = "user" };
        if (originalCaptureDate is { } capture) return Exact(capture, "capture");
        if (metadataDate is { } metadata) return Exact(metadata, "metadata");
        if (folderDate.Precision != DatePrecision.Unknown) return folderDate;
        if (fileCreated is { } created) return Exact(created, "file-created");
        if (fileModified is { } modified) return Exact(modified, "file-modified");
        return new PartialMediaDate(null, null, null, DatePrecision.Unknown, "unknown");
    }

    public static DateTimeOffset? ToSortableInstant(PartialMediaDate value)
    {
        if (value.Instant is not null) return value.Instant;
        if (value.Year is null) return null;
        return new DateTimeOffset(value.Year.Value, value.Month ?? 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private static PartialMediaDate Exact(DateTimeOffset value, string source) =>
        new(value.ToUniversalTime(), value.Year, value.Month, DatePrecision.Exact, source);
}
