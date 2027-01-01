namespace PersonalDAM.Core.Services;

public static class ArchivePath
{
    // Reject only a parent-directory segment, not a valid name such as "..archive".
    public static bool IsInsideRelative(string relativePath) =>
        !Path.IsPathRooted(relativePath) &&
        relativePath != ".." &&
        !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
        !relativePath.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);

    public static bool IsWithinOrEqual(string parent, string candidate) =>
        IsInsideRelative(Path.GetRelativePath(parent, candidate));
}
