using Microsoft.Data.Sqlite;
using PersonalDAM.Core.Interfaces;

namespace PersonalDAM.Infrastructure.Storage;

public sealed class DatabaseBackupService(AppPaths paths) : IBackupService
{
    public Task<string> CreateBackupAsync(string destinationDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(paths.DatabasePath)) throw new FileNotFoundException("Uygulama veritabanı bulunamadı.", paths.DatabasePath);
        Directory.CreateDirectory(destinationDirectory);
        var destination = Path.Combine(destinationDirectory, $"PersonalDAM-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
        Backup(paths.DatabasePath, destination);
        return Task.FromResult(destination);
    }

    public Task RestoreBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(backupPath)) throw new FileNotFoundException("Yedek dosyası bulunamadı.", backupPath);
        if (string.Equals(Path.GetFullPath(backupPath), paths.DatabasePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Açık katalog bir yedek olarak kullanılamaz.");
        Validate(backupPath);
        paths.EnsureDirectories();
        if (File.Exists(paths.DatabasePath))
        {
            var safetyCopy = Path.Combine(paths.BackupDirectory, $"BeforeRestore-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
            Backup(paths.DatabasePath, safetyCopy);
        }
        Backup(backupPath, paths.DatabasePath);
        return Task.CompletedTask;
    }

    private static void Backup(string sourcePath, string destinationPath)
    {
        var sourceBuilder = new SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        var destinationBuilder = new SqliteConnectionStringBuilder { DataSource = destinationPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
        using var source = new SqliteConnection(sourceBuilder.ConnectionString);
        using var destination = new SqliteConnection(destinationBuilder.ConnectionString);
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }

    private static void Validate(string path)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using var connection = new SqliteConnection(builder.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        var result = command.ExecuteScalar()?.ToString();
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SQLite yedeği doğrulanamadı.");
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1";
        try
        {
            if (command.ExecuteScalar() is not "202612230001_InitialCreate")
                throw new InvalidDataException("Katalog sürümü bu uygulamayla uyumlu değil.");
        }
        catch (SqliteException ex) { throw new InvalidDataException("Dosya bir Arşivim kataloğu değil.", ex); }
    }
}
