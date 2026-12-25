using Microsoft.Data.Sqlite;
using PersonalDAM.Core.Enums;
using PersonalDAM.Core.Models;

namespace PersonalDAM.Tests;

public sealed class MusicLibraryTests
{
    [Fact]
    public async Task MusicFilterIncludesNestedAudioWhileAllIncludesMixedMedia()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var folder = Directory.CreateDirectory(Path.Combine(environment.SourceRoot, "Library")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(folder, "Recordings", "2026")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "outside.flac"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(folder, "photo.jpg"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(folder, "video.mp4"), [1, 2]);
        await File.WriteAllBytesAsync(Path.Combine(nested, "recording.wav"), [1, 2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);

        var all = await environment.Catalog.QueryAssetsAsync(new MediaQuery(SourceId: source.Id, FolderPath: folder));
        Assert.Equal(3, all.Count);
        Assert.Equal(3, all.Select(asset => asset.MediaType).Distinct().Count());

        var audio = Assert.Single(await environment.Catalog.QueryAssetsAsync(
            new MediaQuery(MediaType: MediaType.Audio, SourceId: source.Id, FolderPath: folder)));
        Assert.Equal("recording.wav", audio.FileName);
        Assert.Equal("recording", audio.MusicDetails?.Title);
        Assert.Equal("Test Artist", audio.MusicDetails?.Artist);
        Assert.Equal(65_000L, audio.DurationMilliseconds);

        var library = await environment.Catalog.QueryAssetsAsync(new MediaQuery(MediaType: MediaType.Audio, SortBy: "name", Descending: false));
        Assert.Equal(["outside.flac", "recording.wav"], library.Select(asset => asset.FileName));
    }

    [Fact]
    public async Task ExistingCatalogRetainsHistoricalRowsAndArtworkWhenScanningNewAudio()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var existingPath = Path.Combine(environment.SourceRoot, "old.mp3");
        await File.WriteAllBytesAsync(existingPath, [1, 2]);
        var source = await environment.Catalog.AddSourceAsync(environment.SourceRoot);
        await environment.Scanner.ScanSourceAsync(source.Id);
        var existing = Assert.Single(await environment.Catalog.QueryAssetsAsync(new MediaQuery()));

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(environment.Root, "PersonalDAM", "Database", "PersonalDAM.db"),
            Mode = SqliteOpenMode.ReadWrite,
            ForeignKeys = true,
            Pooling = false
        }.ConnectionString;
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("$asset", existing.Id);
        command.CommandText = """
            UPDATE MediaAssets SET IsFavorite = 1 WHERE Id = $asset;
            UPDATE MusicDetails SET AlbumArtworkPath = 'legacy-cover.jpg' WHERE MediaAssetId = $asset;
            INSERT INTO Albums (Name, CreatedUtc, UpdatedUtc) VALUES ('Legacy', '2026-01-01', '2026-01-01');
            INSERT INTO AlbumItems (AlbumId, MediaAssetId, SortOrder) VALUES (last_insert_rowid(), $asset, 0);
            """;
        await command.ExecuteNonQueryAsync();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory;";
        var originalMigration = await command.ExecuteScalarAsync();
        Assert.NotNull(originalMigration);

        await File.WriteAllBytesAsync(existingPath, [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(environment.SourceRoot, "new.wav"), [4, 5]);
        var scan = await environment.Scanner.ScanSourceAsync(source.Id);
        Assert.Equal(1, scan.Added);
        Assert.Equal(1, scan.Updated);

        var preserved = await environment.Catalog.FindAssetAsync(existing.Id);
        Assert.Equal("legacy-cover.jpg", preserved?.MusicDetails?.AlbumArtworkPath);
        command.CommandText = "SELECT IsFavorite FROM MediaAssets WHERE Id = $asset;";
        Assert.Equal(1L, await command.ExecuteScalarAsync());
        command.CommandText = "SELECT COUNT(*) FROM AlbumItems AS item JOIN Albums AS album ON album.Id = item.AlbumId WHERE item.MediaAssetId = $asset AND album.Name = 'Legacy';";
        Assert.Equal(1L, await command.ExecuteScalarAsync());
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory;";
        Assert.Equal(originalMigration, await command.ExecuteScalarAsync());
    }
}
