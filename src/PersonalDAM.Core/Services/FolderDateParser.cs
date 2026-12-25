using System.Globalization;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Core.Services;

public static class FolderDateParser
{
    public static PartialMediaDate Parse(string filePath, string sourceRoot)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (directory is null) return Unknown();
        var relative = Path.GetRelativePath(Path.GetFullPath(sourceRoot), directory);
        if (relative.StartsWith("..", StringComparison.Ordinal)) return Unknown();
        var parts = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < parts.Length; index++)
        {
            if (!TryParseYear(parts[index], out var year)) continue;
            if (index + 1 < parts.Length && TryParseMonth(parts[index + 1], out var month))
                return new PartialMediaDate(null, year, month, DatePrecision.Month, "folder");
            return new PartialMediaDate(null, year, null, DatePrecision.Year, "folder");
        }
        return Unknown();
    }

    private static bool TryParseYear(string value, out int year) =>
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out year) && year is >= 1800 and <= 2200;

    private static bool TryParseMonth(string value, out int month)
    {
        var candidate = value.Trim();
        if (candidate.Contains(' ')) candidate = candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        if (candidate.Contains('-')) candidate = candidate.Split('-', StringSplitOptions.RemoveEmptyEntries)[0];
        return int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out month) && month is >= 1 and <= 12;
    }

    private static PartialMediaDate Unknown() => new(null, null, null, DatePrecision.Unknown, "unknown");
}
