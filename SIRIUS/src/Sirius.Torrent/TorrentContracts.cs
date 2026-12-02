namespace Sirius.Torrenting;

/// <summary>
/// Demande d'ajout d'un téléchargement réel. Un fichier .torrent valide ou un
/// magnet link est obligatoire : le catalogue ne contient aucun média.
/// </summary>
public sealed class DownloadRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? TorrentPath { get; init; }
    public string? MagnetUri { get; init; }
    public required string SavePath { get; init; }
    public required string DisplayName { get; init; }
    public string? CatalogItemId { get; init; }
    public bool AutoStart { get; init; } = true;

    /// <summary>Vrai si la pause a été demandée explicitement par l'utilisateur
    /// (à distinguer d'un téléchargement seulement mis en file d'attente).</summary>
    public bool PausedByUser { get; init; }

    public bool HasSource => !string.IsNullOrWhiteSpace(TorrentPath) || !string.IsNullOrWhiteSpace(MagnetUri);
}

/// <summary>
/// Métadonnées lues depuis un .torrent, avant tout téléchargement.
/// </summary>
public sealed class TorrentPreview
{
    public required string Name { get; init; }
    public required long SizeBytes { get; init; }
    public required int FileCount { get; init; }
    public required string InfoHash { get; init; }
    public int TrackerCount { get; init; }
    public bool IsPrivate { get; init; }
    public string SourcePath { get; init; } = string.Empty;
    public IReadOnlyList<string> Trackers { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();
}

public sealed class TorrentEngineState
{
    public bool IsReady { get; init; }
    public string EngineDescription { get; init; } = string.Empty;
    public long DownloadRate { get; init; }
    public long UploadRate { get; init; }
    public int ActiveDownloads { get; init; }
    public int TotalDownloads { get; init; }
    public int ListenPort { get; init; }
    public bool DhtEnabled { get; init; }
}
