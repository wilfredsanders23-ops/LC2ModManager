namespace LC2ModManager.Models;

public sealed class OnlineModInfo
{
    public int ModId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string PictureUrl { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public int Downloads { get; set; }
    public int Endorsements { get; set; }
    public bool HasGitHubStars { get; set; }
    public int? LatestMainFileId { get; set; }
    public string? LatestMainFileName { get; set; }

    // Unified GitHub store card fields
    public string GitHubRepo { get; set; } = string.Empty;
    public bool IsGitHub => !string.IsNullOrWhiteSpace(GitHubRepo);
    public string ReleaseHtmlUrl { get; set; } = string.Empty;
    public string DirectDownloadUrl { get; set; } = string.Empty;
    public string DirectAssetName { get; set; } = string.Empty;
    public Lc2ModManifest? Manifest { get; set; }
}

public sealed class OnlineModFile
{
    public int FileId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public long SizeInBytes { get; set; }
    public long Date { get; set; }
    public string Description { get; set; } = string.Empty;
}

public sealed class BepInExReleaseInfo
{
    public string BuildNumber { get; set; } = string.Empty;
    public string VersionLabel { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
}

public sealed class NxmLinkInfo
{
    public string GameDomain { get; set; } = string.Empty;
    public int ModId { get; set; }
    public int FileId { get; set; }
    public string? Key { get; set; }
    public long? Expires { get; set; }
    public string? UserId { get; set; }
}

public sealed class GitHubReleaseInfo
{
    public string RepoSlug { get; set; } = string.Empty;
    public string TagName { get; set; } = string.Empty;
    public string ReleaseName { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string HtmlUrl { get; set; } = string.Empty;
    public DateTime PublishedAt { get; set; }
    public string AssetName { get; set; } = string.Empty;
    public string AssetDownloadUrl { get; set; } = string.Empty;
    public long AssetSize { get; set; }
    public string Author { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public int TotalDownloads { get; set; }
}

public sealed class PendingNexusInstall
{
    public int? ModId { get; set; }
    public int? FileId { get; set; }
    public string? GitHubRepo { get; set; }
    public string? GitHubReleaseUrl { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string PictureUrl { get; set; } = string.Empty;
    public DateTime? NexusUpdatedAt { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
}

public sealed class PresetExportPayload
{
    public int SchemaVersion { get; set; } = 1;
    public string PresetName { get; set; } = string.Empty;
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public List<PresetExportModItem> Mods { get; set; } = new();
}

public sealed class PresetExportModItem
{
    public List<string> RelativeKeys { get; set; } = new();
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public int? NexusModId { get; set; }
    public int? NexusFileId { get; set; }
    public string? GitHubRepo { get; set; }
}
