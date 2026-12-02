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
        http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", key);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);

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
                ["position"] = position
            });

            progress?.Report($"fiche préparée : {item.Title}");
        }

        if (rows.Count == 0)
            throw new InvalidOperationException("Aucune fiche valide à publier.");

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

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Écriture refusée par Supabase ({(int)response.StatusCode}). " +
                $"Vérifiez la clé et les politiques d'écriture. Détail : {Shorten(body)}");
        }

        progress?.Report($"{rows.Count} fiche(s) publiée(s) dans {Table}.");
        return rows.Count;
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
            throw new InvalidOperationException(
                $"Envoi de « {Path.GetFileName(file)} » refusé ({(int)response.StatusCode}). " +
                $"Le bucket « {Bucket} » doit exister et accepter l'écriture. Détail : {Shorten(body)}");
        }

        return $"{baseUri.GetLeftPart(UriPartial.Authority)}/storage/v1/object/public/{Bucket}/{path}";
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
