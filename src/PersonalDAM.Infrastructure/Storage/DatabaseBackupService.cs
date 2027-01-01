using Microsoft.Data.Sqlite;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Infrastructure.Persistence;

namespace PersonalDAM.Infrastructure.Storage;

public sealed class DatabaseBackupService(AppPaths paths, CatalogScanGate scanGate) : IBackupService
{
    public async Task<string> CreateBackupAsync(string destinationDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(paths.DatabasePath)) throw new FileNotFoundException("Uygulama veritabanı bulunamadı.", paths.DatabasePath);
        Directory.CreateDirectory(destinationDirectory);
        var destination = Path.Combine(destinationDirectory, $"PersonalDAM-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
        await BackupAsync(paths.DatabasePath, destination, cancellationToken).ConfigureAwait(false);
        return destination;
    }

    public async Task RestoreBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(backupPath)) throw new FileNotFoundException("Yedek dosyası bulunamadı.", backupPath);
        if (string.Equals(Path.GetFullPath(backupPath), paths.DatabasePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Açık katalog bir yedek olarak kullanılamaz.");
        await Task.Run(() => Validate(backupPath), cancellationToken).ConfigureAwait(false);
        using var lease = await scanGate.EnterAsync(cancellationToken).ConfigureAwait(false);
        paths.EnsureDirectories();
        if (File.Exists(paths.DatabasePath))
        {
            var safetyCopy = Path.Combine(paths.BackupDirectory, $"BeforeRestore-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
            await BackupAsync(paths.DatabasePath, safetyCopy, cancellationToken).ConfigureAwait(false);
        }
        await BackupAsync(backupPath, paths.DatabasePath, cancellationToken).ConfigureAwait(false);
    }

    private static async Task BackupAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        const int sqliteBusy = 5, sqliteLocked = 6;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await Task.Run(() => Backup(sourcePath, destinationPath), cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is sqliteBusy or sqliteLocked && attempt < 4)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1)), cancellationToken).ConfigureAwait(false);
            }
        }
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
