using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class CatalogItemViewModel : ObservableObject
{
    public CatalogItemViewModel(CatalogItem item, TorrentAssociation? association)
    {
        Item = item;
        Association = association;
    }

    public CatalogItem Item { get; }
    public TorrentAssociation? Association { get; }

    public string Id => Item.Id;
    public string Title => Item.Title;
    public string Description => Item.Description;
    public string Category => Item.Category;
    public string CoverPath => Item.CoverPath;

    /// <summary>Visuel réellement affichable (fichier local ou URL distante).</summary>
    public bool HasCover
    {
        get
        {
            var path = CoverPath;
            if (string.IsNullOrWhiteSpace(path))
                return false;

            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return true;

            if (path.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
                return true;

            return System.IO.File.Exists(path);
        }
    }

    public bool HasNoCover => !HasCover;

    /// <summary>Repli typographique quand aucun visuel n'est disponible.</summary>
    public string Initials
    {
        get
        {
            var mots = Title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (mots.Length == 0)
                return "SR";

            if (mots.Length == 1)
                return mots[0].Length >= 2 ? mots[0][..2].ToUpperInvariant() : mots[0].ToUpperInvariant();

            return $"{char.ToUpperInvariant(mots[0][0])}{char.ToUpperInvariant(mots[^1][0])}";
        }
    }
    public string? License => Item.License;
    public bool IsDemo => Item.IsDemo;
    public bool IsFeatured => Item.IsFeatured;

    public bool HasTorrentSource => Association is { IsValid: true };

    /// <summary>Fiche servie en téléchargement direct (fichier HTTPS, sans torrent).</summary>
    public bool HasDirectSource => !string.IsNullOrWhiteSpace(Item.DirectUrl);

    public bool HasSource => HasTorrentSource || HasDirectSource;

    /// <summary>Niveau d'abonnement exigé par la fiche (0 = aucun).</summary>
    public int RequiredTier => Item.RequiredTier;

    /// <summary>Fiche annoncée : compte à rebours à la place du bouton Installer.</summary>
    public bool IsComingSoon => Item.IsComingSoon;

    /// <summary>Date de sortie locale, écrite en toutes lettres.</summary>
    public string ReleaseLabel
    {
        get
        {
            if (Item.ReleaseDateUtc is not { } date)
                return string.Empty;

            var local = date.ToLocalTime();
            return $"Sortie le {local.Day} {MoisEnToutesLettres(local.Month)} {local.Year}";
        }
    }

    /// <summary>« J-383 », la forme courte affichée sur les cartes.</summary>
    public string DaysLeftLabel => Item.IsComingSoon ? $"J-{Item.DaysUntilRelease}" : string.Empty;

    private static string MoisEnToutesLettres(int mois) => mois switch
    {
        1 => "janvier", 2 => "février", 3 => "mars", 4 => "avril", 5 => "mai", 6 => "juin",
        7 => "juillet", 8 => "août", 9 => "septembre", 10 => "octobre", 11 => "novembre",
        _ => "décembre"
    };

    public string TierLabel => TierNames.Badge(RequiredTier);

    public string SourceLabel => HasDirectSource
        ? "Téléchargement direct"
        : HasTorrentSource ? "Source BitTorrent associée" : "Aucune source associée";

    public string SizeLabel => Association?.SizeBytes is > 0
        ? ByteFormatter.Format(Association.SizeBytes.Value)
        : Item.DirectSizeBytes is > 0 ? ByteFormatter.Format(Item.DirectSizeBytes.Value) : "—";

    public string ShortInfoHash
    {
        get
        {
            var name = Association?.TorrentFilePath is { Length: > 0 } path
                ? System.IO.Path.GetFileName(path)
                : Association?.MagnetUri;
            return string.IsNullOrWhiteSpace(name) ? "Non associée" : name!;
        }
    }
}