using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PersonalDAM.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PersonalDamDbContext))]
[Migration("202612230001_InitialCreate")]
public sealed class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE MediaSources (
                Id INTEGER NOT NULL CONSTRAINT PK_MediaSources PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL, RootPath TEXT COLLATE NOCASE NOT NULL, IsAvailable INTEGER NOT NULL,
                IsAutomaticScanEnabled INTEGER NOT NULL, LastScanUtc TEXT NULL, LastScanError TEXT NULL);
            CREATE UNIQUE INDEX IX_MediaSources_RootPath ON MediaSources (RootPath);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE MediaFolders (
                Id INTEGER NOT NULL CONSTRAINT PK_MediaFolders PRIMARY KEY AUTOINCREMENT,
                MediaSourceId INTEGER NOT NULL, ParentId INTEGER NULL, FullPath TEXT COLLATE NOCASE NOT NULL,
                Name TEXT NOT NULL, FolderYear INTEGER NULL, FolderMonth INTEGER NULL,
                CONSTRAINT FK_MediaFolders_MediaSources FOREIGN KEY (MediaSourceId) REFERENCES MediaSources (Id) ON DELETE CASCADE,
                CONSTRAINT FK_MediaFolders_Parent FOREIGN KEY (ParentId) REFERENCES MediaFolders (Id) ON DELETE CASCADE);
            CREATE UNIQUE INDEX IX_MediaFolders_Source_Path ON MediaFolders (MediaSourceId, FullPath);
            CREATE INDEX IX_MediaFolders_ParentId ON MediaFolders (ParentId);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE MediaAssets (
                Id INTEGER NOT NULL CONSTRAINT PK_MediaAssets PRIMARY KEY AUTOINCREMENT,
                MediaSourceId INTEGER NOT NULL, MediaFolderId INTEGER NULL, FilePath TEXT COLLATE NOCASE NOT NULL,
                FileName TEXT NOT NULL, Extension TEXT NOT NULL, MediaType INTEGER NOT NULL, FileSize INTEGER NOT NULL,
                FileCreatedUtc TEXT NOT NULL, FileModifiedUtc TEXT NOT NULL, CaptureDateUtc TEXT NULL, MetadataDateUtc TEXT NULL,
                UserDateOverrideUtc TEXT NULL, UserDateOverrideYear INTEGER NULL, UserDateOverrideMonth INTEGER NULL,
                UserDateOverridePrecision INTEGER NOT NULL, FolderYear INTEGER NULL, FolderMonth INTEGER NULL,
                EffectiveDatePrecision INTEGER NOT NULL, EffectiveDateUtc INTEGER NULL, EffectiveYear INTEGER NULL, EffectiveMonth INTEGER NULL,
                Width INTEGER NULL, Height INTEGER NULL,
                DurationMilliseconds INTEGER NULL, FrameRate REAL NULL, CameraModel TEXT NULL, Latitude REAL NULL, Longitude REAL NULL,
                ThumbnailPath TEXT NULL, Description TEXT NULL, IsFavorite INTEGER NOT NULL, Availability INTEGER NOT NULL,
                ContentHash TEXT NULL, LastError TEXT NULL, LastIndexedUtc TEXT NOT NULL,
                CONSTRAINT FK_MediaAssets_MediaSources FOREIGN KEY (MediaSourceId) REFERENCES MediaSources (Id) ON DELETE CASCADE,
                CONSTRAINT FK_MediaAssets_MediaFolders FOREIGN KEY (MediaFolderId) REFERENCES MediaFolders (Id) ON DELETE SET NULL);
            CREATE UNIQUE INDEX IX_MediaAssets_FilePath ON MediaAssets (FilePath);
            CREATE INDEX IX_MediaAssets_Type_Date ON MediaAssets (MediaType, EffectiveDateUtc);
            CREATE INDEX IX_MediaAssets_EffectiveYearMonth ON MediaAssets (EffectiveYear, EffectiveMonth);
            CREATE INDEX IX_MediaAssets_FolderDate ON MediaAssets (FolderYear, FolderMonth);
            CREATE INDEX IX_MediaAssets_Favorite ON MediaAssets (IsFavorite);
            CREATE INDEX IX_MediaAssets_Duplicate ON MediaAssets (FileSize, ContentHash);
            CREATE INDEX IX_MediaAssets_SourceId ON MediaAssets (MediaSourceId);
            CREATE INDEX IX_MediaAssets_FolderId ON MediaAssets (MediaFolderId);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE Albums (Id INTEGER NOT NULL CONSTRAINT PK_Albums PRIMARY KEY AUTOINCREMENT,
                Name TEXT COLLATE NOCASE NOT NULL, Description TEXT NULL, CreatedUtc TEXT NOT NULL, UpdatedUtc TEXT NOT NULL);
            CREATE UNIQUE INDEX IX_Albums_Name ON Albums (Name);
            CREATE TABLE Tags (Id INTEGER NOT NULL CONSTRAINT PK_Tags PRIMARY KEY AUTOINCREMENT, Name TEXT COLLATE NOCASE NOT NULL);
            CREATE UNIQUE INDEX IX_Tags_Name ON Tags (Name);
            CREATE TABLE Playlists (Id INTEGER NOT NULL CONSTRAINT PK_Playlists PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, CreatedUtc TEXT NOT NULL);
            CREATE UNIQUE INDEX IX_Playlists_Name ON Playlists (Name);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE AlbumItems (AlbumId INTEGER NOT NULL, MediaAssetId INTEGER NOT NULL, SortOrder INTEGER NOT NULL,
                CONSTRAINT PK_AlbumItems PRIMARY KEY (AlbumId, MediaAssetId),
                CONSTRAINT FK_AlbumItems_Albums FOREIGN KEY (AlbumId) REFERENCES Albums (Id) ON DELETE CASCADE,
                CONSTRAINT FK_AlbumItems_MediaAssets FOREIGN KEY (MediaAssetId) REFERENCES MediaAssets (Id) ON DELETE CASCADE);
            CREATE INDEX IX_AlbumItems_MediaAssetId ON AlbumItems (MediaAssetId);
            CREATE TABLE MediaTags (MediaAssetId INTEGER NOT NULL, TagId INTEGER NOT NULL,
                CONSTRAINT PK_MediaTags PRIMARY KEY (MediaAssetId, TagId),
                CONSTRAINT FK_MediaTags_MediaAssets FOREIGN KEY (MediaAssetId) REFERENCES MediaAssets (Id) ON DELETE CASCADE,
                CONSTRAINT FK_MediaTags_Tags FOREIGN KEY (TagId) REFERENCES Tags (Id) ON DELETE CASCADE);
            CREATE INDEX IX_MediaTags_TagId ON MediaTags (TagId);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE MusicDetails (MediaAssetId INTEGER NOT NULL CONSTRAINT PK_MusicDetails PRIMARY KEY,
                Title TEXT NULL, Artist TEXT NULL, Album TEXT NULL, Genre TEXT NULL, TrackNumber INTEGER NULL, Year INTEGER NULL,
                AlbumArtworkPath TEXT NULL, AiPrompt TEXT NULL, NegativePrompt TEXT NULL, Lyrics TEXT NULL, AiModel TEXT NULL,
                VersionNumber TEXT NULL, CreationNotes TEXT NULL, IsPublished INTEGER NOT NULL,
                CONSTRAINT FK_MusicDetails_MediaAssets FOREIGN KEY (MediaAssetId) REFERENCES MediaAssets (Id) ON DELETE CASCADE);
            CREATE INDEX IX_MusicDetails_Title ON MusicDetails (Title);
            CREATE INDEX IX_MusicDetails_Artist ON MusicDetails (Artist);
            CREATE TABLE PlaylistItems (PlaylistId INTEGER NOT NULL, MediaAssetId INTEGER NOT NULL, SortOrder INTEGER NOT NULL,
                CONSTRAINT PK_PlaylistItems PRIMARY KEY (PlaylistId, MediaAssetId),
                CONSTRAINT FK_PlaylistItems_Playlists FOREIGN KEY (PlaylistId) REFERENCES Playlists (Id) ON DELETE CASCADE,
                CONSTRAINT FK_PlaylistItems_MediaAssets FOREIGN KEY (MediaAssetId) REFERENCES MediaAssets (Id) ON DELETE CASCADE);
            CREATE INDEX IX_PlaylistItems_MediaAssetId ON PlaylistItems (MediaAssetId);
            """);
        migrationBuilder.Sql("""
            CREATE TABLE PlaybackHistory (Id INTEGER NOT NULL CONSTRAINT PK_PlaybackHistory PRIMARY KEY AUTOINCREMENT,
                MediaAssetId INTEGER NOT NULL, PositionMilliseconds INTEGER NOT NULL, LastPlayedUtc TEXT NOT NULL,
                CONSTRAINT FK_PlaybackHistory_MediaAssets FOREIGN KEY (MediaAssetId) REFERENCES MediaAssets (Id) ON DELETE CASCADE);
            CREATE UNIQUE INDEX IX_PlaybackHistory_MediaAssetId ON PlaybackHistory (MediaAssetId);
            CREATE TABLE ApplicationSettings (Key TEXT NOT NULL CONSTRAINT PK_ApplicationSettings PRIMARY KEY, Value TEXT NOT NULL, UpdatedUtc TEXT NOT NULL);
            CREATE TABLE ScanHistory (Id INTEGER NOT NULL CONSTRAINT PK_ScanHistory PRIMARY KEY AUTOINCREMENT,
                MediaSourceId INTEGER NOT NULL, StartedUtc TEXT NOT NULL, CompletedUtc TEXT NULL, DiscoveredCount INTEGER NOT NULL,
                AddedCount INTEGER NOT NULL, UpdatedCount INTEGER NOT NULL, SkippedCount INTEGER NOT NULL, ErrorCount INTEGER NOT NULL,
                WasCancelled INTEGER NOT NULL, ErrorSummary TEXT NULL);
            CREATE INDEX IX_ScanHistory_Source_Started ON ScanHistory (MediaSourceId, StartedUtc);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE IF EXISTS ScanHistory; DROP TABLE IF EXISTS ApplicationSettings; DROP TABLE IF EXISTS PlaybackHistory; DROP TABLE IF EXISTS PlaylistItems; DROP TABLE IF EXISTS MusicDetails; DROP TABLE IF EXISTS MediaTags; DROP TABLE IF EXISTS AlbumItems; DROP TABLE IF EXISTS Playlists; DROP TABLE IF EXISTS Tags; DROP TABLE IF EXISTS Albums; DROP TABLE IF EXISTS MediaAssets; DROP TABLE IF EXISTS MediaFolders; DROP TABLE IF EXISTS MediaSources;");
    }
}
