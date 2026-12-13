using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Sirius.Core.Common;
using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Sirius.Core.Storage;

namespace Sirius.App.Services;

/// <summary>
/// Catalogue hébergé en ligne (Supabase ou tout serveur HTTPS).
///
/// Deux formats sont acceptés :
/// <list type="bullet">
/// <item>une table Supabase (<c>https://xxx.supabase.co</c> + clé anon) :
/// l'application interroge <c>/rest/v1/catalogue</c> ;</item>
/// <item>un fichier JSON statique (<c>.../catalog.json</c>), avec la même
/// structure que celui produit par SIRIUS Admin.</item>
/// </list>
/// Les visuels et les fichiers <c>.torrent</c> sont téléchargés à la demande et
/// associés aux fiches : le moteur BitTorrent travaille ensuite exactement comme
/// avec un catalogue embarqué.
/// </summary>
public static class RemoteCatalog
{
    private const string DefaultTable = "catalogue";

    private const string SelectColumns =
        "id,title,category,description,cover_url,torrent_url,size_bytes,featured," +
        "file_url,file_size_bytes,niveau,sortie_le,compte_a_rebours";

    /// <summary>Construit l'URL interrogée à partir des préférences.</summary>
    public static string BuildEndpoint(AppSettings settings)
    {
        var url = (settings.RemoteCatalogUrl ?? string.Empty).Trim().TrimEnd('/');

        if (url.Length == 0)
            return string.Empty;

        // URL REST complète ou fichier JSON : on ne touche à rien.
        if (url.Contains("/rest/v1/", StringComparison.OrdinalIgnoreCase) ||
            url.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return url;

        return $"{url}/rest/v1/{DefaultTable}?select={SelectColumns}";
    }

    /// <summary>
    /// Charge le catalogue distant. Retourne null si la fonctionnalité est
    /// désactivée ou si le serveur ne répond pas (le catalogue local est alors
    /// conservé : l'application reste utilisable hors ligne).
    /// </summary>
    public static async Task<IReadOnlyList<CatalogItem>?> LoadAsync(
        AppSettings settings,
        CatalogLinkService links,
        CancellationToken cancellationToken = default)
    {
        if (!settings.RemoteCatalogEnabled || string.IsNullOrWhiteSpace(settings.RemoteCatalogUrl))
            return null;

        var endpoint = BuildEndpoint(settings);
        if (endpoint.Length == 0)
            return null;

        try
        {
            using var http = CreateClient(settings, TimeSpan.FromSeconds(15));

            var body = await FetchAsync(http, endpoint, settings.RemoteCatalogKey, cancellationToken)
                .ConfigureAwait(false);

            if (body is null)
            {
                AppLog.Write("catalogue en ligne", "réponse vide du serveur");
                return null;
            }

            var rows = Parse(body);
            var items = new List<CatalogItem>(rows.Count);
            var baseUri = new Uri(endpoint, UriKind.Absolute);
            var index = 0;

            foreach (var row in rows)
            {
                index++;

                var title = Text(row, "title", "titre", "name", "nom");
                if (string.IsNullOrWhiteSpace(title))
                    continue;

                var id = Text(row, "id", "slug") ?? $"en-ligne-{index}";
                var item = new CatalogItem
                {
                    Id = id,
                    Title = title,
                    Category = Text(row, "category", "categorie", "type") ?? "Catalogue en ligne",
                    Description = Text(row, "description", "resume", "summary") ?? string.Empty,
                    CoverPath = Absolute(baseUri, Text(row, "cover_url", "coverUrl", "cover", "image", "visuel")) ?? string.Empty,
                    SizeBytes = Number(row, "size_bytes", "sizeBytes", "size", "taille"),
                    IsFeatured = Flag(row, "featured", "a_la_une"),
                    TorrentUrl = Absolute(baseUri, Text(row, "torrent_url", "torrentUrl", "torrent")),
                    DirectUrl = Absolute(baseUri, Text(row, "file_url", "fileUrl", "fichier_url", "download_url", "lien_direct")),
                    DirectSizeBytes = Number(row, "file_size_bytes", "fileSizeBytes", "taille_fichier"),
                    // Une colonne « niveau » absente ou nulle vaut 1 : une fiche
                    // du catalogue n'est jamais « libre » par accident. Le 0
                    // explicite reste possible pour un contenu gratuit.
                    RequiredTier = Math.Clamp((int)(Number(row, "niveau", "level", "tier") ?? 1), 0, 3),
                    // Compte à rebours : la fiche est annoncée mais pas encore
                    // sortie. Sans date lisible, aucune bascule : on ne cache
                    // jamais un jeu installable derrière un compte à rebours.
                    ReleaseDateUtc = DateUtc(row, "sortie_le", "release_date", "date_sortie", "sortie"),
                    Countdown = Flag(row, "compte_a_rebours", "countdown", "a_venir")
                };

                item.CoverPath = await CacheCoverAsync(http, item.Id, item.CoverPath, cancellationToken)
                    .ConfigureAwait(false);

                // Aucun visuel en ligne utilisable : on retombe sur un visuel
                // livré avec l'application, plutôt que sur un cadre vide.
                if (item.CoverPath.Length == 0)
                    item.CoverPath = EmbeddedCover(item.Id, item.Title);

                var torrent = await AssociateTorrentAsync(http, baseUri, row, item, links, cancellationToken)
                    .ConfigureAwait(false);

                if (!torrent && string.IsNullOrWhiteSpace(item.DirectUrl))
                    AppLog.Write("catalogue en ligne", $"fiche « {item.Title} » sans source (ni .torrent, ni fichier direct)");

                items.Add(item);
            }

            if (items.Count == 0)
            {
                // Réponse valide mais catalogue vide : le client doit refléter
                // le serveur, donc n'afficher aucune fiche.
                AppLog.Write("catalogue en ligne", "le serveur ne publie aucune fiche");
                return items;
            }

            AppLog.Write("catalogue en ligne", $"{items.Count} fiche(s) chargée(s) depuis {endpoint}");
            return items;
        }
        catch (Exception ex)
        {
            AppLog.Error("catalogue en ligne", ex);
            return null;
        }
    }

    /// <summary>
    /// Rattrapage : si le .torrent n'a pas pu être récupéré au démarrage (réseau
    /// coupé, serveur lent), on le retélécharge au moment où l'utilisateur
    /// lance le téléchargement.
    /// </summary>
    public static async Task<bool> EnsureTorrentAsync(
        CatalogItem item,
        CatalogLinkService links,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (links.Get(item.Id) is { IsValid: true })
            return true;

        if (string.IsNullOrWhiteSpace(item.TorrentUrl))
            return false;

        try
        {
            using var http = CreateClient(settings, TimeSpan.FromSeconds(30));
            var bytes = await http.GetByteArrayAsync(item.TorrentUrl, cancellationToken).ConfigureAwait(false);

            if (bytes.Length == 0)
                return false;

            Directory.CreateDirectory(AppPaths.ImportedTorrentsDirectory);

            var safeId = new string(item.Id.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
            var target = Path.Combine(AppPaths.ImportedTorrentsDirectory, $"en-ligne-{safeId}.torrent");
            await File.WriteAllBytesAsync(target, bytes, cancellationToken).ConfigureAwait(false);

            links.Set(new TorrentAssociation
            {
                CatalogItemId = item.Id,
                TorrentFilePath = target,
                DisplayName = item.Title,
                SizeBytes = item.SizeBytes,
                AssociatedUtc = DateTime.UtcNow
            });

            AppLog.Write("catalogue en ligne", $"source récupérée à la demande pour « {item.Title} »");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error($"catalogue en ligne — rattrapage « {item.Title} »", ex);
            return false;
        }
    }

    // ------------------------------------------------------------------
    // HTTP
    // ------------------------------------------------------------------

    private static HttpClient CreateClient(AppSettings settings, TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");

        var key = (settings.RemoteCatalogKey ?? string.Empty).Trim();
        if (key.Length > 0)
        {
            // Clé « anon » de Supabase : publique par conception, elle ne donne
            // accès qu'à ce que les politiques RLS autorisent en lecture.
            // Les clés JWT s'envoient aussi en Authorization: Bearer ; les
            // nouvelles clés (sb_publishable_…) uniquement en apikey.
            http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", key);

            if (key.Count(c => c == '.') == 2)
                http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + key);
        }

        return http;
    }

    private static async Task<string?> FetchAsync(
        HttpClient http,
        string endpoint,
        string? key,
        CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(endpoint, cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        // Colonnes personnalisées : on retente sans liste de colonnes.
        if (endpoint.Contains("?select=", StringComparison.Ordinal) &&
            response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            var fallback = endpoint[..endpoint.IndexOf("?select=", StringComparison.Ordinal)];
            AppLog.Write("catalogue en ligne", $"select explicite refusé ({(int)response.StatusCode}) → reprise en select=*");

            using var retry = await http.GetAsync(fallback, cancellationToken).ConfigureAwait(false);
            if (retry.IsSuccessStatusCode)
                return await retry.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        AppLog.Write("catalogue en ligne", $"HTTP {(int)response.StatusCode} sur {endpoint}");
        return null;
    }

    /// <summary>
    /// Récupère le visuel une fois pour toutes dans <c>%APPDATA%\SIRIUS\covers</c>.
    /// WPF ne sait pas afficher une image distante de façon fiable (et le cache
    /// d'images ignore les échecs réseau) : en local, le visuel s'affiche
    /// immédiatement et reste disponible hors ligne.
    /// </summary>
    private static async Task<string> CacheCoverAsync(
        HttpClient http,
        string id,
        string url,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            // Chemin déjà local (ou ressource embarquée) : rien à télécharger.
            return url;
        }

        var safeId = new string(id.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
        if (safeId.Length > 80)
            safeId = safeId[..80];

        var target = Path.Combine(AppPaths.CoversDirectory, $"fiche-{safeId}{CoverExtension(uri)}");

        try
        {
            // Le visuel est retéléchargé à chaque démarrage : remplacer
            // cover.jpg sur le serveur suffit donc à changer l'affiche,
            // sans attendre l'expiration d'un cache.
            Directory.CreateDirectory(AppPaths.CoversDirectory);

            var bytes = await http.GetByteArrayAsync(uri, cancellationToken).ConfigureAwait(false);

            if (bytes.Length == 0)
            {
                AppLog.Write("catalogue en ligne", $"visuel vide pour « {id} »");
                return File.Exists(target) ? target : string.Empty;
            }

            await File.WriteAllBytesAsync(target, bytes, cancellationToken).ConfigureAwait(false);
            return target;
        }
        catch (Exception ex)
        {
            AppLog.Error($"catalogue en ligne — visuel « {id} »", ex);

            // Réseau coupé : la copie locale de la dernière ouverture suffit.
            return File.Exists(target) ? target : string.Empty;
        }
    }

    /// <summary>
    /// Visuel de secours embarqué dans l'exécutable. Les noms essayés sont
    /// l'identifiant de la fiche, son titre en tirets et ses initiales
    /// (« grand-theft-auto-vi » → « gta-vi »).
    /// </summary>
    private static string EmbeddedCover(string id, string title)
    {
        foreach (var candidat in CoverCandidates(id, title))
        {
            var chemin = $"Assets/Covers/{candidat}";

            foreach (var extension in new[] { ".jpg", ".jpeg", ".png" })
            {
                var ressource = $"{chemin}{extension}";

                try
                {
                    if (System.Windows.Application.GetResourceStream(
                            new Uri($"pack://application:,,,/{ressource}", UriKind.Absolute)) is not null)
                        return ressource;
                }
                catch
                {
                    // Ressource absente : on essaie le candidat suivant.
                }
            }
        }

        return string.Empty;
    }

    private static IEnumerable<string> CoverCandidates(string id, string title)
    {
        var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in new[] { id, title })
        {
            var slug = Slug(source);
            if (slug.Length > 0 && vus.Add(slug))
                yield return slug;
        }

        var mots = Slug(title).Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (mots.Length > 1)
        {
            var initiales = new string(mots.Select(m => m[0]).ToArray());
            if (vus.Add(initiales))
                yield return initiales;
        }
    }

    private static string Slug(string texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
            return string.Empty;

        var normalise = texte.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalise.Length);

        foreach (var c in normalise)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) ==
                System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;

            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        var resultat = sb.ToString();

        while (resultat.Contains("--", StringComparison.Ordinal))
            resultat = resultat.Replace("--", "-", StringComparison.Ordinal);

        return resultat.Trim('-');
    }

    private static string CoverExtension(Uri uri)
    {
        var extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();

        return extension switch
        {
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" => extension,
            ".webp" => ".webp",
            _ => ".jpg"
        };
    }

    private static async Task<bool> AssociateTorrentAsync(
        HttpClient http,
        Uri baseUri,
        JsonObject row,
        CatalogItem item,
        CatalogLinkService links,
        CancellationToken cancellationToken)
    {
        var torrentUrl = Absolute(baseUri, Text(row, "torrent_url", "torrentUrl", "torrent"));
        var magnet = Text(row, "magnet", "magnet_uri", "magnetUri");

        if (torrentUrl is not null)
        {
            try
            {
                var bytes = await http.GetByteArrayAsync(torrentUrl, cancellationToken).ConfigureAwait(false);
                if (bytes.Length > 0)
                {
                    Directory.CreateDirectory(AppPaths.ImportedTorrentsDirectory);

                    var safeId = new string(item.Id.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
                    var target = Path.Combine(AppPaths.ImportedTorrentsDirectory, $"en-ligne-{safeId}.torrent");
                    await File.WriteAllBytesAsync(target, bytes, cancellationToken).ConfigureAwait(false);

                    links.Set(new TorrentAssociation
                    {
                        CatalogItemId = item.Id,
                        TorrentFilePath = target,
                        DisplayName = item.Title,
                        SizeBytes = item.SizeBytes,
                        AssociatedUtc = DateTime.UtcNow
                    });

                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error($"catalogue en ligne — .torrent « {item.Title} »", ex);
            }
        }

        if (!string.IsNullOrWhiteSpace(magnet))
        {
            links.Set(new TorrentAssociation
            {
                CatalogItemId = item.Id,
                MagnetUri = magnet,
                DisplayName = item.Title,
                SizeBytes = item.SizeBytes,
                AssociatedUtc = DateTime.UtcNow
            });

            return true;
        }

        return false;
    }

    // ------------------------------------------------------------------
    // Lecture tolérante du JSON
    // ------------------------------------------------------------------

    private static List<JsonObject> Parse(string body)
    {
        var node = JsonNode.Parse(body);

        return node switch
        {
            JsonArray array => array.OfType<JsonObject>().ToList(),
            JsonObject obj when obj["items"] is JsonArray items => items.OfType<JsonObject>().ToList(),
            JsonObject single => new List<JsonObject> { single },
            _ => new List<JsonObject>()
        };
    }

    private static string? Text(JsonObject row, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!row.TryGetPropertyValue(key, out var value) || value is null)
                continue;

            var text = value is JsonValue scalar && scalar.TryGetValue<string>(out var str)
                ? str
                : value.ToString();

            if (!string.IsNullOrWhiteSpace(text))
                return text.Trim();
        }

        return null;
    }

    private static long? Number(JsonObject row, params string[] keys)
    {
        var text = Text(row, keys);
        return long.TryParse(text, out var value) && value > 0 ? value : null;
    }

    /// <summary>Lit une date ISO (2027-12-31 ou 2027-12-31T23:59:59Z), en UTC.</summary>
    private static DateTime? DateUtc(JsonObject row, params string[] keys)
    {
        var texte = Text(row, keys);
        if (string.IsNullOrWhiteSpace(texte))
            return null;

        if (!DateTimeOffset.TryParse(texte, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var lu))
            return null;

        return lu.UtcDateTime;
    }

    private static bool Flag(JsonObject row, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!row.TryGetPropertyValue(key, out var value) || value is null)
                continue;

            if (value is JsonValue scalar && scalar.TryGetValue<bool>(out var flag))
                return flag;

            var text = value.ToString();
            if (bool.TryParse(text, out var parsed))
                return parsed;

            if (text is "1" or "oui" or "yes")
                return true;
        }

        return false;
    }

    private static string? Absolute(Uri baseUri, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return absolute.ToString();
        }

        return Uri.TryCreate(baseUri, candidate, out var resolved) ? resolved.ToString() : null;
    }
}
