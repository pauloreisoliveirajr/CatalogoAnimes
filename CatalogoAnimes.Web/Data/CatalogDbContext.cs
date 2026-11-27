using Microsoft.EntityFrameworkCore;

namespace CatalogoAnimes.Web.Data;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Anime> Animes => Set<Anime>();
    public DbSet<AnimeFolder> Folders => Set<AnimeFolder>();
    public DbSet<VideoFile> Videos => Set<VideoFile>();
    public DbSet<ScanRun> Scans => Set<ScanRun>();
    public DbSet<ReviewItem> ReviewItems => Set<ReviewItem>();
    public DbSet<OnlineMetadata> Metadata => Set<OnlineMetadata>();
    public DbSet<MetadataJob> MetadataJobs => Set<MetadataJob>();
    public DbSet<MetadataCandidate> MetadataCandidates => Set<MetadataCandidate>();
    public DbSet<ManualPoster> ManualPosters => Set<ManualPoster>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Anime>().HasIndex(anime => anime.NormalizedTitle);
        model.Entity<ManualPoster>().HasKey(poster => poster.AnimeId);
        model.Entity<Anime>().HasOne(anime => anime.ManualPoster).WithOne()
            .HasForeignKey<ManualPoster>(poster => poster.AnimeId);
        model.Entity<AnimeFolder>().HasIndex(folder => new { folder.SourceId, folder.PathKey }).IsUnique();
        model.Entity<VideoFile>().HasIndex(video => new { video.SourceId, video.PathKey }).IsUnique();
        model.Entity<ReviewItem>().HasIndex(item => new { item.SourceId, item.PathKey }).IsUnique();
        model.Entity<ScanRun>().HasIndex(scan => new { scan.SourceId, scan.StartedAt });
        model.Entity<OnlineMetadata>().HasKey(metadata => metadata.AnimeId);
        model.Entity<OnlineMetadata>().HasIndex(metadata => metadata.NextTranslationAttemptAt);
        model.Entity<OnlineMetadata>().Property(metadata => metadata.Revision).IsConcurrencyToken();
        model.Entity<OnlineMetadata>().HasOne(metadata => metadata.Anime).WithOne(anime => anime.Metadata)
            .HasForeignKey<OnlineMetadata>(metadata => metadata.AnimeId);
        model.Entity<MetadataJob>().HasIndex(job => new { job.ScanRunId, job.AnimeId }).IsUnique();
        model.Entity<MetadataJob>().HasIndex(job => new { job.Status, job.NextAttemptAt });
        model.Entity<MetadataCandidate>().HasIndex(candidate => new
        {
            candidate.AnimeId, candidate.ExternalCategory, candidate.ExternalId
        }).IsUnique();
    }
}
