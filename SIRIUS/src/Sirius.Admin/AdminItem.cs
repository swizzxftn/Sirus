using System.ComponentModel;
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

    /// <summary>Niveau d'abonnement requis : 1 petits jeux, 2 avec les moyens, 3 tous.</summary>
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

    /// <summary>Niveau d'abonnement, écrit en clair pour la liste et le formulaire.</summary>
    public string LevelText => Niveau switch
    {
        3 => "Niveau 3 — tous les jeux",
        2 => "Niveau 2 — petits et moyens jeux",
        _ => "Niveau 1 — petits jeux"
    };

    public string LevelBadge => Niveau switch
    {
        3 => "NIVEAU 3",
        2 => "NIVEAU 2",
        _ => "NIVEAU 1"
    };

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
            return $"{etat} · niveau {Niveau} · {torrent} · {cover}";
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
