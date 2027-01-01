using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalDAM.Core.Entities;

namespace PersonalDAM.Infrastructure.Persistence;

public sealed class PersonalDamDbContext(DbContextOptions<PersonalDamDbContext> options) : DbContext(options)
{
    internal const string DetachedSourcePrefix = "Archive.DetachedSource.";
    internal IQueryable<MediaSource> ActiveSources => MediaSources.Where(source =>
        !ApplicationSettings.Any(setting => setting.Key == DetachedSourcePrefix + source.Id));
    internal IQueryable<MediaAsset> ActiveAssets => MediaAssets.Where(asset =>
        !ApplicationSettings.Any(setting => setting.Key == DetachedSourcePrefix + asset.MediaSourceId));
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<MediaSource> MediaSources => Set<MediaSource>();
    public DbSet<MediaFolder> MediaFolders => Set<MediaFolder>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<MediaTag> MediaTags => Set<MediaTag>();
    public DbSet<MusicDetails> MusicDetails => Set<MusicDetails>();
    public DbSet<Playlist> Playlists => Set<Playlist>();
    public DbSet<PlaylistItem> PlaylistItems => Set<PlaylistItem>();
    public DbSet<PlaybackHistory> PlaybackHistory => Set<PlaybackHistory>();
    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();
    public DbSet<ScanHistory> ScanHistory => Set<ScanHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MediaSource>(entity =>
        {
            entity.HasIndex(x => x.RootPath).IsUnique();
            entity.Property(x => x.RootPath).UseCollation("NOCASE");
            entity.Property(x => x.Name).HasMaxLength(260);
        });

        modelBuilder.Entity<MediaFolder>(entity =>
        {
            entity.HasIndex(x => new { x.MediaSourceId, x.FullPath }).IsUnique();
            entity.Property(x => x.FullPath).UseCollation("NOCASE");
            entity.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.MediaSource).WithMany(x => x.MediaFolders).HasForeignKey(x => x.MediaSourceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MediaAsset>(entity =>
        {
            entity.HasIndex(x => x.FilePath).IsUnique();
            entity.Property(x => x.FilePath).UseCollation("NOCASE");
            entity.HasIndex(x => new { x.MediaType, x.EffectiveDateUtc });
            entity.HasIndex(x => new { x.EffectiveYear, x.EffectiveMonth });
            entity.HasIndex(x => new { x.FolderYear, x.FolderMonth });
            entity.HasIndex(x => new { x.FileSize, x.ContentHash });
            entity.Property(x => x.EffectiveDateUtc).HasConversion(new DateTimeOffsetToBinaryConverter());
            entity.HasOne(x => x.MediaSource).WithMany(x => x.MediaAssets).HasForeignKey(x => x.MediaSourceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.MediaFolder).WithMany(x => x.MediaAssets).HasForeignKey(x => x.MediaFolderId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Tag>(entity =>
        {
            entity.HasIndex(x => x.Name).IsUnique();
            entity.Property(x => x.Name).UseCollation("NOCASE").HasMaxLength(100);
        });

        modelBuilder.Entity<MediaTag>(entity =>
        {
            entity.HasKey(x => new { x.MediaAssetId, x.TagId });
            entity.HasOne(x => x.MediaAsset).WithMany(x => x.MediaTags).HasForeignKey(x => x.MediaAssetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Tag).WithMany(x => x.MediaTags).HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MusicDetails>(entity =>
        {
            entity.HasKey(x => x.MediaAssetId);
            entity.HasOne(x => x.MediaAsset).WithOne(x => x.MusicDetails).HasForeignKey<MusicDetails>(x => x.MediaAssetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => x.Title);
            entity.HasIndex(x => x.Artist);
        });

        modelBuilder.Entity<Playlist>(entity => entity.HasIndex(x => x.Name).IsUnique());
        modelBuilder.Entity<PlaylistItem>(entity =>
        {
            entity.HasKey(x => new { x.PlaylistId, x.MediaAssetId });
            entity.HasOne(x => x.Playlist).WithMany(x => x.Items).HasForeignKey(x => x.PlaylistId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.MediaAsset).WithMany().HasForeignKey(x => x.MediaAssetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlaybackHistory>(entity =>
        {
            entity.HasIndex(x => x.MediaAssetId).IsUnique();
            entity.HasOne(x => x.MediaAsset).WithMany().HasForeignKey(x => x.MediaAssetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ApplicationSetting>(entity => entity.HasKey(x => x.Key));
        modelBuilder.Entity<ScanHistory>(entity => entity.HasIndex(x => new { x.MediaSourceId, x.StartedUtc }));
    }
}
