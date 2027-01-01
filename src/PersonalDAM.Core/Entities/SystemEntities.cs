namespace PersonalDAM.Core.Entities;

public sealed class ApplicationSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}

public sealed class ScanHistory
{
    public long Id { get; set; }
    public long MediaSourceId { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset? CompletedUtc { get; set; }
    public int DiscoveredCount { get; set; }
    public int AddedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int SkippedCount { get; set; }
    public int ErrorCount { get; set; }
    public bool WasCancelled { get; set; }
    public string? ErrorSummary { get; set; }
}
