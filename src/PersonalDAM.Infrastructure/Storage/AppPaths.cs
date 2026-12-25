namespace PersonalDAM.Infrastructure.Storage;

public sealed class AppPaths
{
    public AppPaths(string? localAppData = null)
    {
        var root = Path.Combine(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PersonalDAM");
        Root = root;
        DatabaseDirectory = Path.Combine(root, "Database");
        DatabasePath = Path.Combine(DatabaseDirectory, "PersonalDAM.db");
        CacheDirectory = Path.Combine(root, "Cache");
        ThumbnailDirectory = Path.Combine(CacheDirectory, "Thumbnails");
        BackupDirectory = Path.Combine(root, "Backups");
        LogDirectory = Path.Combine(root, "Logs");
    }

    public string Root { get; }
    public string DatabaseDirectory { get; }
    public string DatabasePath { get; }
    public string CacheDirectory { get; }
    public string ThumbnailDirectory { get; }
    public string BackupDirectory { get; }
    public string LogDirectory { get; }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(DatabaseDirectory);
        Directory.CreateDirectory(ThumbnailDirectory);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(LogDirectory);
    }
}
