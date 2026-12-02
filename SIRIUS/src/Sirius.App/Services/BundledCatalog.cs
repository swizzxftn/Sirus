using System.IO;
using System.Text.Json;
using System.Windows;
using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Sirius.Core.Storage;

namespace Sirius.App.Services;

/// <summary>
/// Charge les fiches embarquées dans l'exécutable par SIRIUS Admin.
/// Le manifeste et les fichiers (visuels, .torrent) sont des ressources WPF :
/// ils voyagent dans le fichier unique Sirius.exe.
/// </summary>
public static class BundledCatalog
{
    public const string Root = "Assets/Bundled";
    public const string ManifestPath = Root + "/catalog.json";

    /// <summary>Retourne null si l'exécutable n'embarque aucun catalogue personnalisé.</summary>
    public static IReadOnlyList<CatalogItem>? TryLoad(CatalogLinkService links)
    {
        try
        {
            var json = ReadResourceText(ManifestPath);
            if (json is null)
                return null;

            var manifest = JsonSerializer.Deserialize<BundledCatalogManifest>(json, JsonStore<BundledCatalogManifest>.JsonOptions);
            if (manifest is null || manifest.Items.Count == 0)
                return null;

            var items = new List<CatalogItem>(manifest.Items.Count);

            foreach (var entry in manifest.Items)
            {
                if (string.IsNullOrWhiteSpace(entry.Title))
                    continue;

                var item = new CatalogItem
                {
                    Id = string.IsNullOrWhiteSpace(entry.Id) ? $"item-{items.Count + 1}" : entry.Id,
                    Title = entry.Title,
                    Category = entry.Category,
                    Description = entry.Description,
                    CoverPath = entry.Cover ?? string.Empty,
                    SizeBytes = entry.SizeBytes,
                    IsFeatured = entry.Featured
                };

                if (!string.IsNullOrWhiteSpace(entry.Torrent))
                {
                    var torrentPath = ExtractTorrent(item.Id, entry.Torrent!);
                    if (torrentPath is not null)
                    {
                        links.Set(new TorrentAssociation
                        {
                            CatalogItemId = item.Id,
                            TorrentFilePath = torrentPath,
                            DisplayName = item.Title,
                            SizeBytes = entry.SizeBytes,
                            AssociatedUtc = DateTime.UtcNow
                        });
                    }
                }

                items.Add(item);
            }

            AppLog.Write("catalogue", $"{items.Count} fiche(s) embarquée(s) chargée(s) depuis l'exécutable.");
            return items;
        }
        catch (Exception ex)
        {
            AppLog.Error("catalogue embarqué", ex);
            return null;
        }
    }

    /// <summary>Recopie le .torrent embarqué dans le dossier utilisateur pour que le moteur puisse le lire.</summary>
    private static string? ExtractTorrent(string id, string resourcePath)
    {
        try
        {
            var bytes = ReadResourceBytes(resourcePath);
            if (bytes is null || bytes.Length == 0)
                return null;

            Directory.CreateDirectory(AppPaths.ImportedTorrentsDirectory);
            var safeId = new string(id.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
            var target = Path.Combine(AppPaths.ImportedTorrentsDirectory, $"embarque-{safeId}.torrent");
            File.WriteAllBytes(target, bytes);
            return target;
        }
        catch (Exception ex)
        {
            AppLog.Error("extraction .torrent", ex);
            return null;
        }
    }

    private static string? ReadResourceText(string path)
    {
        var bytes = ReadResourceBytes(path);
        return bytes is null ? null : System.Text.Encoding.UTF8.GetString(bytes);
    }

    private static byte[]? ReadResourceBytes(string path)
    {
        // Une ressource absente lève une IOException : c'est le cas nominal
        // d'un client compilé sans passer par SIRIUS Admin.
        var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/{path}", UriKind.Absolute))?.Stream;
        if (stream is null)
            return null;

        using (stream)
        using (var buffer = new MemoryStream())
        {
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }
}
