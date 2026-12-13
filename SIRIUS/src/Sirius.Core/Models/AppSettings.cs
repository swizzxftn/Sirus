namespace Sirius.Core.Models;

/// <summary>
/// Point d'accès du catalogue hébergé, livré en valeurs par défaut dans le
/// client. La clé <c>anon</c> est publique par
/// conception : ce sont les politiques RLS du projet qui limitent la lecture.
/// </summary>
public static class SiriusCloud
{
    public const string Url = "https://bihdcohcjnzdtfeisfwj.supabase.co";

    /// <summary>Adresse publique du site : elle porte la page d'appairage du QR code.</summary>
    public const string Site = "https://sirusss.vercel.app";

    public const string AnonKey =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImJpaGRjb2hjam56ZHRmZWlzZndqIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTYyMTY1MTUsImV4cCI6MjExMTc5MjUxNX0.E3QoD6BDk738880VtZ-9U-2QpJqewtVJRGH8g08O1q0";
}

public enum SiriusPlan
{
    Free = 0,
    Premium = 1
}

public enum DownloadState
{
    Queued,
    Connecting,
    Downloading,
    Paused,
    Verifying,
    Completed,
    Error
}

public sealed class AppSettings
{
    public string DownloadDirectory { get; set; } = string.Empty;
    public int MaxConcurrentDownloads { get; set; } = 3;
    public double ReferenceBandwidthMbps { get; set; }
    public bool StartWithWindows { get; set; }
    public bool AnimationsEnabled { get; set; } = true;
    public bool ReducedAnimations { get; set; }
    public bool HasSeenWelcome { get; set; }

    /// <summary>Pseudo affiché dans le client (modale « Compte SIRUS »).</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Mode débit maximal : aucune limite Sirius, aucun plafond d'envoi.</summary>

    /// <summary>Pose un refus d'exécution sur les programmes téléchargés.</summary>
    public bool ProtegerExecutables { get; set; } = true;

    // --- Abonnement (Supabase Auth + table abonnements) ---
    public string SubscriptionEmail { get; set; } = string.Empty;
    public string SubscriptionAccessToken { get; set; } = string.Empty;
    public string SubscriptionRefreshToken { get; set; } = string.Empty;
    public string SubscriptionUserId { get; set; } = string.Empty;
    public DateTime SubscriptionExpiresUtc { get; set; }
    public DateTime SubscriptionCheckedUtc { get; set; }
    public bool SubscriptionActive { get; set; }

    /// <summary>Niveau d'abonnement (1 = petits jeux, 2 = + moyens, 3 = tous).</summary>
    public int SubscriptionTier { get; set; }

    /// <summary>Date de fin de l'abonnement, telle que fournie par le serveur.</summary>
    public DateTime? SubscriptionEndUtc { get; set; }

    /// <summary>Catalogue servi par Supabase (ou tout hébergement HTTPS).</summary>
    public bool RemoteCatalogEnabled { get; set; } = true;
    public string RemoteCatalogUrl { get; set; } = SiriusCloud.Url;
    public string RemoteCatalogKey { get; set; } = SiriusCloud.AnonKey;

    /// <summary>Les valeurs par défaut du cloud ont déjà été appliquées (migration unique).</summary>
    public bool CloudDefaultsApplied { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public void Normalize()
    {
        MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, 1, 10);
        ReferenceBandwidthMbps = Math.Max(0, ReferenceBandwidthMbps);
        // Migration unique : un fichier de réglages antérieur n'avait ni URL ni
        // clé ; on y installe le catalogue hébergé livré avec l'application.
        if (!CloudDefaultsApplied)
        {
            RemoteCatalogEnabled = true;
            RemoteCatalogUrl = SiriusCloud.Url;
            RemoteCatalogKey = SiriusCloud.AnonKey;
            CloudDefaultsApplied = true;
        }

        RemoteCatalogUrl = (RemoteCatalogUrl ?? string.Empty).Trim().TrimEnd('/');
        RemoteCatalogKey = (RemoteCatalogKey ?? string.Empty).Trim();
    }
}

public sealed class CatalogItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string CoverPath { get; set; } = string.Empty;
    public long? SizeBytes { get; set; }
    public string? Version { get; set; }
    public string? License { get; set; }
    public bool IsDemo { get; set; }
    public bool IsFeatured { get; set; }

    /// <summary>URL HTTPS d'un fichier à télécharger directement (sans BitTorrent).</summary>
    public string? DirectUrl { get; set; }

    /// <summary>Taille annoncée du fichier direct, si connue.</summary>
    public long? DirectSizeBytes { get; set; }

    /// <summary>URL HTTPS du .torrent fourni par le catalogue en ligne (rattrapage à la demande).</summary>
    public string? TorrentUrl { get; set; }

    /// <summary>Niveau d'abonnement requis pour lancer ce contenu (1 à 3, 0 = aucun).</summary>
    public int RequiredTier { get; set; }

    /// <summary>
    /// Date de sortie annoncée (UTC). Tant qu'elle est dans le futur et que
    /// <see cref="Countdown"/> est vrai, la fiche n'est pas installable : elle
    /// affiche un compte à rebours à la place du bouton Installer.
    /// </summary>
    public DateTime? ReleaseDateUtc { get; set; }

    /// <summary>Le catalogue demande un compte à rebours pour cette fiche.</summary>
    public bool Countdown { get; set; }

    /// <summary>Vrai quand la fiche est annoncée mais pas encore sortie.</summary>
    public bool IsComingSoon => Countdown && ReleaseDateUtc is { } date && date > DateTime.UtcNow;

    /// <summary>Jours restants avant la sortie (0 si la date est passée).</summary>
    public int DaysUntilRelease => ReleaseDateUtc is { } date
        ? Math.Max(0, (int)Math.Ceiling((date - DateTime.UtcNow).TotalDays))
        : 0;
}

public sealed class TorrentAssociation
{
    public string CatalogItemId { get; set; } = string.Empty;
    public string? TorrentFilePath { get; set; }
    public string? MagnetUri { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public long? SizeBytes { get; set; }
    public DateTime AssociatedUtc { get; set; } = DateTime.UtcNow;

    public bool IsValid => !string.IsNullOrWhiteSpace(TorrentFilePath) || !string.IsNullOrWhiteSpace(MagnetUri);
}

public sealed class DownloadRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = string.Empty;
    public string? CatalogItemId { get; set; }
    public string? TorrentFilePath { get; set; }
    public string? MagnetUri { get; set; }

    /// <summary>Téléchargement HTTP direct (catalogue en ligne) : pas de moteur BitTorrent.</summary>
    public string? DirectUrl { get; set; }

    public string SavePath { get; set; } = string.Empty;
    public long TotalBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }
    public bool Completed { get; set; }
    public bool AutoStart { get; set; } = true;
    public bool PausedByUser { get; set; }
}

public sealed class DownloadSnapshot
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public long TotalBytes { get; set; }
    public long DownloadedBytes { get; set; }
    public double Progress { get; set; }
    public long DownloadRate { get; set; }
    public long UploadRate { get; set; }
    public int ConnectedPeers { get; set; }
    public int KnownPeers { get; set; }
    public int Seeds { get; set; }
    public TimeSpan? Eta { get; set; }
    public DownloadState State { get; set; }
    public string? ErrorMessage { get; set; }
    public string SavePath { get; set; } = string.Empty;
    public string? CatalogItemId { get; set; }
    public string? InfoHash { get; set; }

    /// <summary>Nombre de trackers annoncés par le .torrent.</summary>
    public int TrackerTotal { get; set; }

    /// <summary>Nombre de trackers qui répondent réellement.</summary>
    public int TrackerOk { get; set; }

    /// <summary>Résumé lisible de l'état des trackers (diagnostic des 0 pair).</summary>
    public string? TrackerSummary { get; set; }

    /// <summary>Vrai quand plus rien n'avance alors qu'il reste des octets :
    /// typiquement une fin de téléchargement sans source disponible.</summary>
    public bool Stalled { get; set; }

    public bool IsVerifying => State == DownloadState.Verifying;
}

/// <summary>
/// Manifeste produit par SIRIUS Admin : il décrit les fiches de catalogue
/// embarquées dans l'exécutable client (visuels et fichiers .torrent inclus).
/// </summary>
public sealed class BundledCatalogManifest
{
    public string? Brand { get; set; }
    public List<BundledCatalogEntry> Items { get; set; } = new();
}

public sealed class BundledCatalogEntry
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Chemin de ressource embarquée du visuel, ex. Assets/Bundled/item-1/cover.jpg.</summary>
    public string? Cover { get; set; }

    /// <summary>Chemin de ressource embarquée du fichier .torrent.</summary>
    public string? Torrent { get; set; }

    public long? SizeBytes { get; set; }
    public bool Featured { get; set; }
}

public sealed class LibraryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTime CompletedUtc { get; set; } = DateTime.UtcNow;
    public string Location { get; set; } = string.Empty;
    public string? InfoHash { get; set; }
    public string? SourceTitle { get; set; }
    public string? TorrentPath { get; set; }

    /// <summary>Fiche du catalogue d'origine (pour connaître le niveau requis).</summary>
    public string? CatalogItemId { get; set; }

    /// <summary>
    /// Palier exigé, mémorisé au moment de l'installation (1 Basic, 2 Plus,
    /// 3 Max, 0 inconnu). Un jeu déjà installé reste donc verrouillé même si
    /// sa fiche disparaît du catalogue en ligne.
    /// </summary>
    public int RequiredTier { get; set; }

    /// <summary>
    /// Visuel de la fiche, mémorisé à l'installation : la bibliothèque garde
    /// l'image du jeu même si la fiche change ou disparaît du serveur.
    /// </summary>
    public string? CoverPath { get; set; }
}

public sealed class StartupProgress
{
    public required string Step { get; init; }
    public required int Percent { get; init; }
}

public sealed class AccountStatus
{
    public string DisplayName { get; init; } = "Explorateur Sirius";
    public SiriusPlan Plan { get; init; } = SiriusPlan.Free;
    public bool IsPremium => Plan == SiriusPlan.Premium;
    public string PlanLabel => IsPremium ? "SIRIUS PREMIUM" : "SIRIUS FREE";
}

public sealed class RecentItem
{
    public string CatalogItemId { get; set; } = string.Empty;
    public DateTime ViewedUtc { get; set; } = DateTime.UtcNow;
}