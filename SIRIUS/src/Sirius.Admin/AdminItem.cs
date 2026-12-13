using System.ComponentModel;
using System.Globalization;
using Sirius.Core.Common;
using System.IO;
using System.Runtime.CompilerServices;

namespace Sirius.Admin;

/// <summary>Une fiche de catalogue préparée dans l'atelier.</summary>
public sealed class AdminItem : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private string _category = "Jeu vidéo";
    private string _description = string.Empty;
    private string _coverPath = string.Empty;
    private string _torrentPath = string.Empty;
    private string _filePath = string.Empty;
    private bool _featured = true;
    private bool _countdown;
    private string _releaseDate = string.Empty;
    private int _niveau = 1;
    private string? _publishedId;
    private string? _coverUrl;
    private string? _torrentUrl;
    private string? _fileUrl;

    /// <summary>Identifiant de la ligne publiée (slug) : sert à la supprimer en ligne.</summary>
    public string? PublishedId
    {
        get => _publishedId;
        set
        {
            if (Set(ref _publishedId, value))
            {
                OnPropertyChanged(nameof(IsPublished));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>Visuel actuellement en ligne (bucket « sirius »).</summary>
    public string? CoverUrl
    {
        get => _coverUrl;
        set
        {
            if (Set(ref _coverUrl, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>.torrent actuellement en ligne.</summary>
    public string? TorrentUrl
    {
        get => _torrentUrl;
        set
        {
            if (Set(ref _torrentUrl, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Fichier direct actuellement en ligne.</summary>
    public string? FileUrl
    {
        get => _fileUrl;
        set
        {
            if (Set(ref _fileUrl, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Vrai si la fiche existe déjà sur le serveur.</summary>
    public bool IsPublished => !string.IsNullOrWhiteSpace(_publishedId);

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    public string Category
    {
        get => _category;
        set => Set(ref _category, value);
    }

    public string Description
    {
        get => _description;
        set => Set(ref _description, value);
    }

    public string CoverPath
    {
        get => _coverPath;
        set
        {
            if (Set(ref _coverPath, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    public string TorrentPath
    {
        get => _torrentPath;
        set
        {
            if (Set(ref _torrentPath, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Fichier distribué en téléchargement direct (sans torrent).</summary>
    public string FilePath
    {
        get => _filePath;
        set
        {
            if (Set(ref _filePath, value))
                OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Abonnement requis : 1 Basic, 2 Plus, 3 Max.</summary>
    public int Niveau
    {
        get => _niveau;
        set
        {
            var clamped = Math.Clamp(value, 1, 3);
            if (Set(ref _niveau, clamped))
            {
                OnPropertyChanged(nameof(Summary));
                OnPropertyChanged(nameof(LevelText));
                OnPropertyChanged(nameof(LevelBadge));
            }
        }
    }

    public bool Featured
    {
        get => _featured;
        set => Set(ref _featured, value);
    }

    /// <summary>
    /// Le jeu est annoncé mais pas encore sorti : le site et le launcher
    /// affichent un compte à rebours à la place du bouton Installer.
    /// </summary>
    public bool Countdown
    {
        get => _countdown;
        set
        {
            if (Set(ref _countdown, value))
            {
                OnPropertyChanged(nameof(ReleaseHint));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>Date de sortie écrite AAAA-MM-JJ (vide = aucune date).</summary>
    public string ReleaseDateText
    {
        get => _releaseDate;
        set
        {
            if (Set(ref _releaseDate, (value ?? string.Empty).Trim()))
            {
                OnPropertyChanged(nameof(ReleaseHint));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>Date lue en UTC (fin de journée), ou null si le texte est invalide.</summary>
    public DateTime? ReleaseDateUtc => DateTime.TryParseExact(
        _releaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour)
        ? DateTime.SpecifyKind(jour.AddHours(23).AddMinutes(59), DateTimeKind.Utc)
        : null;

    /// <summary>Ce que l'administrateur doit comprendre avant de publier.</summary>
    public string ReleaseHint => !Countdown
        ? "Aucun compte à rebours : la fiche reste installable."
        : ReleaseDateUtc is { } date
            ? $"Compte à rebours jusqu'au {date.ToLocalTime():dd/MM/yyyy} 23:59 — le bouton Installer disparaît jusque-là."
            : "Date absente ou illisible : saisissez AAAA-MM-JJ, sinon aucun compte à rebours ne sera publié.";

    /// <summary>Abonnement requis, écrit en clair pour la liste et le formulaire.</summary>
    public string LevelText => TierNames.Label(Niveau);

    public string LevelBadge => TierNames.Badge(Niveau);

    public string Summary
    {
        get
        {
            var torrent = !string.IsNullOrWhiteSpace(TorrentPath) ? Path.GetFileName(TorrentPath)
                : !string.IsNullOrWhiteSpace(FilePath) ? Path.GetFileName(FilePath)
                : !string.IsNullOrWhiteSpace(TorrentUrl) ? "source en ligne"
                : !string.IsNullOrWhiteSpace(FileUrl) ? "fichier direct en ligne"
                : "aucune source";

            var cover = !string.IsNullOrWhiteSpace(CoverPath) ? Path.GetFileName(CoverPath)
                : !string.IsNullOrWhiteSpace(CoverUrl) ? "visuel en ligne"
                : "aucun visuel";

            var etat = IsPublished ? "publiée" : "brouillon";
            return $"{etat} · {TierNames.Short(Niveau)} · {torrent} · {cover}";
        }
    }

    public bool IsValid => !string.IsNullOrWhiteSpace(Title);

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        OnPropertyChanged(nameof(IsValid));
        return true;
    }

    private void OnPropertyChanged(string? propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
