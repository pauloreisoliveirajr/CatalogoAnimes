using CatalogoAnimes.Web.Metadata;

namespace CatalogoAnimes.Web.Data;

public enum SourceStatus { Unknown, Available, Unavailable, PermissionDenied, Partial }
public enum ScanStatus { Running, Succeeded, Unavailable, PermissionDenied, Partial, Cancelled, Interrupted }
public enum AnimeKind { Unknown, Movie, Tv }
public enum MetadataStatus { Pending, Matched, NeedsReview, NoMatch, NoSynopsis, Retrying, Unavailable }
public enum MetadataJobStatus { Pending, Processing, Completed }

public sealed class Source
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string RootPath { get; set; } = "";
    public int FolderDepth { get; set; } = 1;
    public bool CaseSensitive { get; set; }
    public SourceStatus Status { get; set; }
    public DateTime? LastSuccessfulScanAt { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public bool IsDemo { get; set; }
}

public sealed class Anime
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string NormalizedTitle { get; set; } = "";
    public AnimeKind Kind { get; set; }
    public int? Year { get; set; }
    public string? ManualDescription { get; set; }
    public DateTime? ManuallyReviewedAt { get; set; }
    public bool IsFavorite { get; set; }
    public List<AnimeFolder> Folders { get; set; } = [];
    public OnlineMetadata? Metadata { get; set; }
    public ManualPoster? ManualPoster { get; set; }
}

public sealed class ManualPoster
{
    public int AnimeId { get; set; }
    public Guid Version { get; set; }
    public byte[] Contents { get; set; } = [];
}

public sealed class AnimeFolder
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public int AnimeId { get; set; }
    public Anime Anime { get; set; } = null!;
    public string RelativePath { get; set; } = "";
    public string PathKey { get; set; } = "";
    public bool NeedsReview { get; set; }
    public List<VideoFile> Videos { get; set; } = [];
}

public sealed class VideoFile
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public int FolderId { get; set; }
    public AnimeFolder Folder { get; set; } = null!;
    public string RelativePath { get; set; } = "";
    public string PathKey { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime ModifiedAt { get; set; }
    public bool IsPresent { get; set; }
    public int? Season { get; set; }
    public int? Episode { get; set; }
    public int? LastSeenScanId { get; set; }
}

public sealed class ScanRun
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public ScanStatus Status { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int FilesFound { get; set; }
    public int FoldersFound { get; set; }
    public int MissingFiles { get; set; }
    public string? Progress { get; set; }
    public string? Error { get; set; }
}

public sealed class ReviewItem
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public string RelativePath { get; set; } = "";
    public string PathKey { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool IsPresent { get; set; }
    public int? LastSeenScanId { get; set; }
}

public sealed class OnlineMetadata
{
    public int AnimeId { get; set; }
    public Anime Anime { get; set; } = null!;
    public string Provider { get; set; } = KitsuClient.ProviderName;
    public int? ExternalId { get; set; }
    public AnimeKind ExternalCategory { get; set; }
    public string? SourceUrl { get; set; }
    public string? PosterUrl { get; set; }
    public string? Synopsis { get; set; }
    public string? SynopsisPtBr { get; set; }
    public int TranslationOffset { get; set; }
    public int TranslationAttempts { get; set; }
    public DateTime? NextTranslationAttemptAt { get; set; }
    public string? Language { get; set; }
    public int? Year { get; set; }
    public string? Genres { get; set; }
    public DateTime? LastSuccessfulLookupAt { get; set; }
    public MetadataStatus Status { get; set; }
    public string? Error { get; set; }
    public int Revision { get; set; }
}

public sealed class MetadataJob
{
    public int Id { get; set; }
    public int AnimeId { get; set; }
    public Anime Anime { get; set; } = null!;
    public int? ScanRunId { get; set; }
    public ScanRun? ScanRun { get; set; }
    public MetadataJobStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class MetadataCandidate
{
    public int Id { get; set; }
    public int AnimeId { get; set; }
    public Anime Anime { get; set; } = null!;
    public int ExternalId { get; set; }
    public AnimeKind ExternalCategory { get; set; }
    public string Title { get; set; } = "";
    public string? OriginalTitle { get; set; }
    public int? Year { get; set; }
    public DateTime FetchedAt { get; set; }
}
