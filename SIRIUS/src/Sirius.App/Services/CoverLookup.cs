using System.IO;
using Sirius.Core.Models;
using Sirius.Core.Services;
using Sirius.Core.Storage;

namespace Sirius.App.Services;

/// <summary>
/// Retrouve le visuel d'un contenu installé, dans cet ordre :
/// celui mémorisé à l'installation, celui de la fiche du catalogue, celui du
/// .torrent d'origine, une fiche au titre proche, puis une image du dossier.
/// </summary>
public static class CoverLookup
{
    public static string Resolve(LibraryEntry entry, CatalogService catalog, CatalogLinkService links)
    {
        if (!string.IsNullOrWhiteSpace(entry.CoverPath) && IsUsable(entry.CoverPath))
            return entry.CoverPath;

        if (!string.IsNullOrWhiteSpace(entry.CatalogItemId) &&
            catalog.Get(entry.CatalogItemId!) is { } fiche &&
            !string.IsNullOrWhiteSpace(fiche.CoverPath))
            return fiche.CoverPath;

        if (!string.IsNullOrWhiteSpace(entry.TorrentPath))
        {
            var association = links.All.FirstOrDefault(a =>
                !string.IsNullOrWhiteSpace(a.TorrentFilePath) &&
                string.Equals(a.TorrentFilePath, entry.TorrentPath, StringComparison.OrdinalIgnoreCase));

            var parTorrent = association is null ? null : catalog.Get(association.CatalogItemId);

            if (parTorrent is not null && !string.IsNullOrWhiteSpace(parTorrent.CoverPath))
                return parTorrent.CoverPath;
        }

        foreach (var titre in new[] { entry.Name, entry.SourceTitle })
        {
            if (string.IsNullOrWhiteSpace(titre))
                continue;

            var correspondance = catalog.GetAll().FirstOrDefault(i =>
                !string.IsNullOrWhiteSpace(i.Title) &&
                !string.IsNullOrWhiteSpace(i.CoverPath) &&
                (titre!.Contains(i.Title, StringComparison.OrdinalIgnoreCase) ||
                 i.Title.Contains(titre, StringComparison.OrdinalIgnoreCase)));

            if (correspondance is not null)
                return correspondance.CoverPath;
        }

        return FindLocalCover(entry.Location);
    }

    public static bool IsUsable(string path)
        => LooksLikeResource(path) || File.Exists(path);

    public static bool LooksLikeResource(string path)
        => path.StartsWith("pack://", StringComparison.OrdinalIgnoreCase) ||
           path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
           path.StartsWith("Assets\\", StringComparison.OrdinalIgnoreCase);

    public static string FindLocalCover(string dossier)
    {
        if (string.IsNullOrWhiteSpace(dossier) || !Directory.Exists(dossier))
            return string.Empty;

        try
        {
            var images = Directory
                .EnumerateFiles(dossier, "*", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    var extension = Path.GetExtension(f);
                    return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            if (images.Count == 0)
                return string.Empty;

            var preferee = images.FirstOrDefault(f =>
            {
                var nom = Path.GetFileNameWithoutExtension(f);
                return nom.Equals("cover", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("jaquette", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("folder", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("logo", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("icon", StringComparison.OrdinalIgnoreCase);
            });

            return preferee ?? images[0];
        }
        catch
        {
            return string.Empty;
        }
    }
}
