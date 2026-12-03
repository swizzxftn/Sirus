using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Sirius.Core.Models;

namespace Sirius.Admin;

/// <summary>
/// Publie les fiches de l'atelier sur le projet Supabase : les visuels et les
/// fichiers <c>.torrent</c> partent dans le bucket <c>sirius</c>, les lignes
/// dans la table <c>public.catalogue</c>. Le client, qui interroge ce même
/// projet, voit alors les modifications sans être recompilé.
/// </summary>
public static class SupabasePublisher
{
    public const string Bucket = "sirius";
    private const string Table = "catalogue";

    /// <summary>Retourne le nombre de fiches publiées.</summary>
    public static async Task<int> PublishAsync(
        string projectUrl,
        string key,
        IReadOnlyList<AdminItem> items,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = (projectUrl ?? string.Empty).Trim().TrimEnd('/');

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("URL du projet Supabase invalide (elle doit commencer par https://).");
        }

        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Clé Supabase manquante.");

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        ApplyKey(http, key);

        var rows = new List<Dictionary<string, object?>>();
        var position = 0;

        foreach (var item in items.Where(i => i.IsValid))
        {
            position++;
            var slug = Slugify(item.Title, position);

            string? coverUrl = null;
            string? torrentUrl = null;

            if (!string.IsNullOrWhiteSpace(item.CoverPath) && File.Exists(item.CoverPath))
            {
                coverUrl = await UploadAsync(http, baseUri, $"{slug}/cover{Path.GetExtension(item.CoverPath).ToLowerInvariant()}",
                    item.CoverPath, cancellationToken).ConfigureAwait(false);
                progress?.Report($"visuel envoyé : {slug}/cover{Path.GetExtension(item.CoverPath).ToLowerInvariant()}");
            }

            if (!string.IsNullOrWhiteSpace(item.TorrentPath) && File.Exists(item.TorrentPath))
            {
                torrentUrl = await UploadAsync(http, baseUri, $"{slug}/source.torrent",
                    item.TorrentPath, cancellationToken).ConfigureAwait(false);
                progress?.Report($"torrent envoyé : {slug}/source.torrent");
            }

            string? fileUrl = null;
            long? fileSize = null;

            if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
            {
                var extension = Path.GetExtension(item.FilePath);
                var name = string.IsNullOrWhiteSpace(extension) ? "fichier" : "fichier" + extension.ToLowerInvariant();

                fileUrl = await UploadAsync(http, baseUri, $"{slug}/{name}", item.FilePath, cancellationToken)
                    .ConfigureAwait(false);
                fileSize = new FileInfo(item.FilePath).Length;

                progress?.Report($"fichier envoyé : {slug}/{name} ({fileSize / 1024 / 1024} Mo)");
            }

            rows.Add(new Dictionary<string, object?>
            {
                ["id"] = slug,
                ["title"] = item.Title.Trim(),
                ["category"] = item.Category?.Trim() ?? string.Empty,
                ["description"] = item.Description?.Trim() ?? string.Empty,
                ["cover_url"] = coverUrl,
                ["torrent_url"] = torrentUrl,
                ["file_url"] = fileUrl,
                ["file_size_bytes"] = fileSize,
                ["featured"] = item.Featured,
                ["niveau"] = Math.Clamp(item.Niveau, 1, 3),
                ["position"] = position
            });

            item.PublishedId = slug;
            progress?.Report($"fiche préparée : {item.Title}");
        }

        if (rows.Count == 0)
            throw new InvalidOperationException("Aucune fiche valide à publier.");

        // Une table créée avant l'ajout de certaines colonnes (file_url, …)
        // déclenche PGRST204. On retire la colonne fautive et on réessaie :
        // la publication passe sur un schéma plus ancien.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var payload = JsonSerializer.Serialize(rows);

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl}/rest/v1/{Table}?on_conflict=id")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

            request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                progress?.Report($"{rows.Count} fiche(s) publiée(s) dans {Table}.");
                return rows.Count;
            }

            var missing = MissingColumn(body);
            if (missing is not null)
            {
                foreach (var row in rows)
                    row.Remove(missing);

                progress?.Report($"colonne « {missing} » absente du schéma : ignorée (ajoutez-la avec supabase/installation.sql).");
                continue;
            }

            var hint = body.Contains("row-level security", StringComparison.OrdinalIgnoreCase)
                ? "Clé publique (« anon ») : l'écriture de la table est bloquée par les RLS. Utilisez la clé « service_role »."
                : "Vérifiez les politiques d'écriture de la table catalogue.";

            throw new InvalidOperationException(
                $"Écriture refusée par Supabase ({(int)response.StatusCode}). {hint} Détail : {Shorten(body)}");
        }

        throw new InvalidOperationException(
            "Le schéma de la table catalogue ne correspond pas. Exécutez supabase/installation.sql pour la mettre à jour.");
    }

    /// <summary>
    /// Supprime une fiche du catalogue en ligne (et son dossier de stockage).
    /// Le client ne la voit plus au démarrage suivant.
    /// </summary>
    public static async Task DeleteAsync(
        string projectUrl,
        string key,
        AdminItem item,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = (projectUrl ?? string.Empty).Trim().TrimEnd('/');

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("URL du projet Supabase invalide.");

        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Clé Supabase manquante.");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        ApplyKey(http, key);

        var identifiant = item.PublishedId;
        var titre = item.Title.Trim();

        if (string.IsNullOrWhiteSpace(identifiant) && string.IsNullOrWhiteSpace(titre))
            return;

        // 1. Ligne du catalogue : par identifiant publié, sinon par titre exact.
        var filtre = !string.IsNullOrWhiteSpace(identifiant)
            ? $"id=eq.{Uri.EscapeDataString(identifiant!)}"
            : $"title=eq.{Uri.EscapeDataString(titre)}";

        using (var request = new HttpRequestMessage(HttpMethod.Delete, $"{baseUrl}/rest/v1/{Table}?{filtre}"))
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException(
                    $"Suppression refusée par Supabase ({(int)response.StatusCode}) : {Shorten(body)}");
            }
        }

        progress?.Report($"fiche supprimée du catalogue : {titre}");

        // 2. Fichiers du dossier de stockage (visuel, .torrent, fichier).
        if (!string.IsNullOrWhiteSpace(identifiant))
        {
            var corps = JsonSerializer.Serialize(new { prefixes = new[] { $"{identifiant}/" } });

            using var request = new HttpRequestMessage(
                HttpMethod.Delete,
                $"{baseUrl}/storage/v1/object/{Bucket}")
            {
                Content = new StringContent(corps, Encoding.UTF8, "application/json")
            };

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);

            progress?.Report(response.IsSuccessStatusCode
                ? $"fichiers supprimés du bucket : {identifiant}/"
                : "fichiers du bucket conservés (suppression facultative).");
        }

        item.PublishedId = null;
    }

    /// <summary>
    /// Lit le rôle inscrit dans le JWT de la clé : <c>anon</c> (publique, soumise
    /// aux RLS) ou <c>service_role</c> (écriture totale, à garder sur le poste).
    /// </summary>
    public static string? InspectRole(string? key)
    {
        var raw = (key ?? string.Empty).Trim();

        // Nouvelles clés Supabase (2025) : préfixe explicite, pas de JWT.
        if (raw.StartsWith("sb_secret_", StringComparison.Ordinal))
            return "service_role";

        if (raw.StartsWith("sb_publishable_", StringComparison.Ordinal))
            return "anon";

        try
        {
            var parts = raw.Split('.');
            if (parts.Length < 2)
                return null;

            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');

            using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
            return document.RootElement.TryGetProperty("role", out var role) ? role.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Vérifie que le bucket existe, avec un message utile s'il manque.</summary>
    public static async Task EnsureBucketAsync(string projectUrl, string key, CancellationToken cancellationToken = default)
    {
        var baseUrl = (projectUrl ?? string.Empty).Trim().TrimEnd('/');

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        ApplyKey(http, key);

        using var response = await http
            .GetAsync($"{baseUrl}/storage/v1/bucket/{Bucket}", cancellationToken)
            .ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        throw new InvalidOperationException(
            $"Le bucket « {Bucket} » est introuvable ({(int)response.StatusCode}). " +
            "Exécutez supabase/installation.sql dans Supabase (SQL Editor) : il crée la table, le bucket et les droits de lecture. " +
            $"Détail : {Shorten(body)}");
    }

    private static async Task<string> UploadAsync(
        HttpClient http,
        Uri baseUri,
        string path,
        string file,
        CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);

        var url = new Uri(baseUri, $"/storage/v1/object/{Bucket}/{path}");
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new ByteArrayContent(bytes)
        };

        request.Content.Headers.ContentType = new MediaTypeHeaderValue(MimeFor(Path.GetExtension(file)));
        request.Headers.TryAddWithoutValidation("x-upsert", "true");

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var hint = body.Contains("row-level security", StringComparison.OrdinalIgnoreCase)
                ? "La clé utilisée est publique (« anon ») : l'écriture est bloquée par les règles RLS. " +
                  "Saisissez la clé « service_role » dans le champ Clé, ou activez le bloc « écriture » de supabase/installation.sql."
                : $"Le bucket « {Bucket} » doit exister et accepter l'écriture.";

            throw new InvalidOperationException(
                $"Envoi de « {Path.GetFileName(file)} » refusé ({(int)response.StatusCode}). {hint} Détail : {Shorten(body)}");
        }

        return $"{baseUri.GetLeftPart(UriPartial.Authority)}/storage/v1/object/public/{Bucket}/{path}";
    }

    /// <summary>
    /// Une clé JWT s'envoie en « apikey » + « Authorization: Bearer » ; les
    /// nouvelles clés (sb_secret_ / sb_publishable_) uniquement en « apikey ».
    /// </summary>
    private static void ApplyKey(HttpClient http, string key)
    {
        http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", key);

        if (key.Count(c => c == '.') == 2)
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    /// <summary>Extrait le nom de colonne d'une erreur PostgREST « PGRST204 ».</summary>
    private static string? MissingColumn(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.Contains("PGRST204", StringComparison.OrdinalIgnoreCase))
            return null;

        var match = System.Text.RegularExpressions.Regex.Match(
            body, @"Could not find the '([^']+)' column");

        return match.Success ? match.Groups[1].Value : null;
    }

    private static string MimeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".torrent" => "application/x-bittorrent",
        _ => "application/octet-stream"
    };

    private static string Slugify(string value, int fallbackIndex)
    {
        var normalized = (value ?? string.Empty).Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();

        foreach (var character in normalized)
        {
            if (char.IsLetterOrDigit(character) && character < 128)
                builder.Append(char.ToLowerInvariant(character));
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length == 0)
            slug = $"fiche-{fallbackIndex}";

        return slug.Length > 48 ? slug[..48].Trim('-') : slug;
    }

    private static string Shorten(string? body)
        => string.IsNullOrWhiteSpace(body) ? "(aucun détail)" :
           body.Length > 300 ? body[..300] + "…" : body;
}
