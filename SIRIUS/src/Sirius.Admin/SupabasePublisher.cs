using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Sirius.Admin;

/// <summary>
/// Écrit le catalogue sur le projet Supabase : les visuels, les <c>.torrent</c>
/// et les fichiers directs partent dans le bucket <c>sirius</c>, les fiches
/// dans <c>public.catalogue</c>. Le client, qui lit ce même projet au
/// démarrage, affiche donc exactement ce que l'atelier a publié.
///
/// Toutes les requêtes utilisent la session de l'administrateur connecté : les
/// politiques RLS du projet décident de ce qui est permis, aucune clé secrète
/// ne circule dans l'application.
/// </summary>
public static class SupabasePublisher
{
    public const string Bucket = "sirius";
    private const string Table = "catalogue";

    private const string Columns =
        "id,title,category,description,cover_url,torrent_url,file_url,file_size_bytes,niveau,featured,position,sortie_le,compte_a_rebours";

    // ------------------------------------------------------------------
    // Lecture du catalogue en ligne
    // ------------------------------------------------------------------

    /// <summary>Récupère les fiches déjà publiées pour les éditer dans l'atelier.</summary>
    public static async Task<List<AdminItem>> FetchAsync(
        SupabaseSession session,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        using var http = CreateClient(session, TimeSpan.FromSeconds(30));

        using var response = await http
            .GetAsync($"{session.BaseUrl}/rest/v1/{Table}?select={Columns}&order=position.asc,created_at.asc", cancellationToken)
            .ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Lecture du catalogue refusée ({(int)response.StatusCode}) : {Shorten(body)}");

        var fiches = new List<AdminItem>();
        var array = JsonNode.Parse(string.IsNullOrWhiteSpace(body) ? "[]" : body) as JsonArray;

        if (array is null)
            return fiches;

        foreach (var row in array.OfType<JsonObject>())
        {
            var item = new AdminItem
            {
                PublishedId = Text(row, "id"),
                Title = Text(row, "title") ?? "Sans titre",
                Category = Text(row, "category") ?? "Jeu vidéo",
                Description = Text(row, "description") ?? string.Empty,
                CoverUrl = Text(row, "cover_url"),
                TorrentUrl = Text(row, "torrent_url"),
                FileUrl = Text(row, "file_url"),
                Niveau = (int)(Number(row, "niveau") ?? 1),
                Featured = Flag(row, "featured"),
                Countdown = Flag(row, "compte_a_rebours"),
                ReleaseDateText = JourCourt(Text(row, "sortie_le"))
            };

            fiches.Add(item);
        }

        progress?.Report($"{fiches.Count} fiche(s) lue(s) sur le serveur.");
        return fiches;
    }

    /// <summary>« 2027-12-31T23:59:00+00:00 » → « 2027-12-31 ».</summary>
    private static string JourCourt(string? texte)
        => texte is { Length: >= 10 } ? texte[..10] : string.Empty;

    // ------------------------------------------------------------------
    // Publication
    // ------------------------------------------------------------------

    /// <summary>Publie (ou met à jour) toutes les fiches valides. Retourne le nombre envoyé.</summary>
    public static async Task<int> PublishAsync(
        SupabaseSession session,
        IReadOnlyList<AdminItem> items,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var valides = items.Where(i => i.IsValid).ToList();

        if (valides.Count == 0)
            throw new InvalidOperationException("Aucune fiche valide à publier.");

        using var http = CreateClient(session, TimeSpan.FromMinutes(5));

        var position = 0;

        foreach (var item in valides)
        {
            position++;
            await SaveAsync(http, session, item, position, progress, cancellationToken).ConfigureAwait(false);
        }

        progress?.Report($"{position} fiche(s) publiée(s) dans {Table}.");
        return position;
    }

    /// <summary>Publie une seule fiche : création si elle n'a jamais été publiée, sinon mise à jour.</summary>
    private static async Task SaveAsync(
        HttpClient http,
        SupabaseSession session,
        AdminItem item,
        int position,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var creation = string.IsNullOrWhiteSpace(item.PublishedId);
        var slug = creation ? Slugify(item.Title, position) : item.PublishedId!;

        string? coverUrl = null;
        string? torrentUrl = null;
        string? fileUrl = null;
        long? fileSize = null;

        if (!string.IsNullOrWhiteSpace(item.CoverPath) && File.Exists(item.CoverPath))
        {
            var name = $"cover{Path.GetExtension(item.CoverPath).ToLowerInvariant()}";
            coverUrl = await UploadAsync(http, session, $"{slug}/{name}", item.CoverPath, progress, cancellationToken)
                .ConfigureAwait(false);
            item.CoverUrl = coverUrl;
        }

        if (!string.IsNullOrWhiteSpace(item.TorrentPath) && File.Exists(item.TorrentPath))
        {
            torrentUrl = await UploadAsync(http, session, $"{slug}/source.torrent", item.TorrentPath, progress, cancellationToken)
                .ConfigureAwait(false);
            item.TorrentUrl = torrentUrl;
        }

        if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
        {
            var extension = Path.GetExtension(item.FilePath).ToLowerInvariant();
            var name = string.IsNullOrWhiteSpace(extension) ? "fichier" : "fichier" + extension;

            fileUrl = await UploadAsync(http, session, $"{slug}/{name}", item.FilePath, progress, cancellationToken)
                .ConfigureAwait(false);
            fileSize = new FileInfo(item.FilePath).Length;
            item.FileUrl = fileUrl;
        }

        // Champs toujours envoyés : le reste n'est transmis que s'il change, pour
        // ne jamais effacer un visuel ou un fichier déjà publié.
        var row = new Dictionary<string, object?>
        {
            ["title"] = item.Title.Trim(),
            ["category"] = item.Category?.Trim() ?? string.Empty,
            ["description"] = item.Description?.Trim() ?? string.Empty,
            ["featured"] = item.Featured,
            ["niveau"] = Math.Clamp(item.Niveau, 1, 3),
            ["position"] = position,
            // Compte à rebours : sans date lisible, on n'annonce rien du tout
            // (plutôt que d'afficher une carte « à venir » impossible à lever).
            ["compte_a_rebours"] = item.Countdown && item.ReleaseDateUtc is not null,
            ["sortie_le"] = item.Countdown && item.ReleaseDateUtc is { } sortie
                ? sortie.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : null
        };

        if (coverUrl is not null)
            row["cover_url"] = coverUrl;

        if (torrentUrl is not null)
            row["torrent_url"] = torrentUrl;

        if (fileUrl is not null)
        {
            row["file_url"] = fileUrl;
            row["file_size_bytes"] = fileSize;
        }

        if (creation)
            row["id"] = slug;

        for (var attempt = 0; attempt < 6; attempt++)
        {
            var payload = JsonSerializer.Serialize(new[] { row });
            var methode = creation ? HttpMethod.Post : HttpMethod.Patch;
            var url = creation
                ? $"{session.BaseUrl}/rest/v1/{Table}?on_conflict=id"
                : $"{session.BaseUrl}/rest/v1/{Table}?id=eq.{Uri.EscapeDataString(slug)}";

            using var request = new HttpRequestMessage(methode, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

            if (creation)
                request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
            else
                request.Headers.TryAddWithoutValidation("Prefer", "return=minimal");

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                item.PublishedId = slug;
                progress?.Report($"{(creation ? "fiche publiée" : "fiche mise à jour")} : {item.Title}");
                return;
            }

            var missing = MissingColumn(body);
            if (missing is not null && row.Remove(missing))
            {
                progress?.Report($"colonne « {missing} » absente du schéma : ignorée (voir supabase/installation.sql).");
                continue;
            }

            var hint = body.Contains("row-level security", StringComparison.OrdinalIgnoreCase)
                ? "La clé utilisée n'a pas le droit d'écrire : collez la clé service_role du projet (Project Settings → API)."
                : "Vérifiez que supabase/installation.sql a bien été exécuté sur ce projet.";

            throw new InvalidOperationException(
                $"Écriture refusée par Supabase ({(int)response.StatusCode}). {hint} Détail : {Shorten(body)}");
        }

        throw new InvalidOperationException(
            "Le schéma de la table catalogue ne correspond pas : exécutez supabase/installation.sql.");
    }

    // ------------------------------------------------------------------
    // Suppression
    // ------------------------------------------------------------------

    /// <summary>
    /// Supprime une fiche du catalogue en ligne et son dossier de stockage :
    /// le client ne la voit plus au démarrage suivant.
    /// </summary>
    public static async Task DeleteAsync(
        SupabaseSession session,
        AdminItem item,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        using var http = CreateClient(session, TimeSpan.FromSeconds(40));

        var identifiant = item.PublishedId;
        var titre = item.Title.Trim();

        if (string.IsNullOrWhiteSpace(identifiant) && string.IsNullOrWhiteSpace(titre))
        {
            progress?.Report("Rien à supprimer : cette fiche n'a jamais été publiée.");
            return;
        }

        var filtre = !string.IsNullOrWhiteSpace(identifiant)
            ? $"id=eq.{Uri.EscapeDataString(identifiant!)}"
            : $"title=eq.{Uri.EscapeDataString(titre)}";

        using (var request = new HttpRequestMessage(HttpMethod.Delete, $"{session.BaseUrl}/rest/v1/{Table}?{filtre}"))
        using (var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException(
                    $"Suppression refusée par Supabase ({(int)response.StatusCode}) : {Shorten(body)}");
            }
        }

        progress?.Report($"fiche supprimée du catalogue : {titre}");

        if (!string.IsNullOrWhiteSpace(identifiant))
        {
            var corps = JsonSerializer.Serialize(new { prefixes = new[] { $"{identifiant}/" } });

            using var request = new HttpRequestMessage(HttpMethod.Delete, $"{session.BaseUrl}/storage/v1/object/{Bucket}")
            {
                Content = new StringContent(corps, Encoding.UTF8, "application/json")
            };

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);

            progress?.Report(response.IsSuccessStatusCode
                ? $"fichiers supprimés du bucket : {identifiant}/"
                : "fichiers du bucket conservés (suppression facultative).");
        }

        item.PublishedId = null;
        item.CoverUrl = null;
        item.TorrentUrl = null;
        item.FileUrl = null;
    }

    /// <summary>
    /// Contrôle de bout en bout, sans rien modifier au catalogue :
    /// lecture de la table, présence du bucket, droit d'écriture sur le stockage
    /// (fichier témoin créé puis supprimé) et droit de suppression sur la table.
    /// Chaque ligne du rapport est aussi envoyée au journal de l'atelier.
    /// </summary>
    public static async Task<bool> DiagnoseAsync(
        SupabaseSession session,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var ok = true;
        void Ligne(string texte, bool succes)
        {
            ok &= succes;
            progress?.Report((succes ? "OK   " : "ÉCHEC") + " · " + texte);
        }

        using var http = CreateClient(session, TimeSpan.FromSeconds(25));

        Ligne($"projet {session.BaseUrl}", true);

        // 1. Lecture de la table
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"{session.BaseUrl}/rest/v1/{Table}?select=id&limit=1");
            request.Headers.TryAddWithoutValidation("Prefer", "count=exact");

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var portee = response.Content.Headers.TryGetValues("Content-Range", out var valeurs)
                ? valeurs.FirstOrDefault()
                : null;

            Ligne(response.IsSuccessStatusCode
                    ? $"table « {Table} » lisible ({portee ?? "contenu reçu"})"
                    : $"table « {Table} » illisible — {(int)response.StatusCode} : {Shorten(body)}",
                response.IsSuccessStatusCode);
        }
        catch (Exception ex)
        {
            Ligne($"table « {Table} » : {ex.Message}", false);
        }

        // 2. Bucket de stockage
        try
        {
            using var response = await http
                .GetAsync($"{session.BaseUrl}/storage/v1/bucket/{Bucket}", cancellationToken)
                .ConfigureAwait(false);

            Ligne(response.IsSuccessStatusCode
                    ? $"bucket « {Bucket} » présent"
                    : $"bucket « {Bucket} » absent — il sera créé à la publication ; " +
                      "sinon supabase/installation.sql, ou Supabase → Storage → New bucket « sirius » (public)",
                response.IsSuccessStatusCode);
        }
        catch (Exception ex)
        {
            Ligne($"bucket « {Bucket} » : {ex.Message}", false);
        }

        // 3. Droit d'écriture dans le stockage (fichier témoin)
        var temoin = $"_diagnostic/{DateTime.UtcNow:HHmmss}.txt";
        try
        {
            using var contenu = new ByteArrayContent(Encoding.UTF8.GetBytes("sirius"));
            contenu.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");

            using var request = new HttpRequestMessage(
                HttpMethod.Post, $"{session.BaseUrl}/storage/v1/object/{Bucket}/{temoin}")
            {
                Content = contenu
            };
            request.Headers.TryAddWithoutValidation("x-upsert", "true");

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            Ligne(response.IsSuccessStatusCode
                    ? "écriture dans le bucket autorisée"
                    : $"écriture refusée — {(int)response.StatusCode} : {Shorten(body)}",
                response.IsSuccessStatusCode);

            if (response.IsSuccessStatusCode)
            {
                using var suppression = new HttpRequestMessage(
                    HttpMethod.Delete, $"{session.BaseUrl}/storage/v1/object/{Bucket}/{temoin}");
                using var reponseSuppression = await http
                    .SendAsync(suppression, cancellationToken)
                    .ConfigureAwait(false);

                Ligne("fichier témoin supprimé", reponseSuppression.IsSuccessStatusCode);
            }
        }
        catch (Exception ex)
        {
            Ligne($"écriture dans le bucket : {ex.Message}", false);
        }

        // 4. Droit de suppression sur la table (identifiant inexistant : rien n'est effacé)
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Delete, $"{session.BaseUrl}/rest/v1/{Table}?id=eq._diagnostic_");
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            Ligne(response.IsSuccessStatusCode
                    ? "droit de suppression sur le catalogue confirmé"
                    : $"suppression refusée — {(int)response.StatusCode} : {Shorten(body)}",
                response.IsSuccessStatusCode);
        }
        catch (Exception ex)
        {
            Ligne($"suppression sur le catalogue : {ex.Message}", false);
        }

        return ok;
    }

    /// <summary>Vérifie que le bucket existe, avec un message utile s'il manque.</summary>
    public static async Task EnsureBucketAsync(
        SupabaseSession session,
        CancellationToken cancellationToken = default)
    {
        using var http = CreateClient(session, TimeSpan.FromSeconds(20));

        using var response = await http
            .GetAsync($"{session.BaseUrl}/storage/v1/bucket/{Bucket}", cancellationToken)
            .ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        // Le bucket manque : on le crée s'il y a le droit de le faire (clé
        // service_role). Sinon on explique quoi faire à la main.
        var corps = JsonSerializer.Serialize(new { id = Bucket, name = Bucket, @public = true });

        using var creation = new HttpRequestMessage(HttpMethod.Post, $"{session.BaseUrl}/storage/v1/bucket")
        {
            Content = new StringContent(corps, Encoding.UTF8, "application/json")
        };

        using var reponseCreation = await http.SendAsync(creation, cancellationToken).ConfigureAwait(false);

        if (reponseCreation.IsSuccessStatusCode || (int)reponseCreation.StatusCode is 409)
            return;

        var detail = await reponseCreation.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        throw new InvalidOperationException(
            $"Le bucket « {Bucket} » est introuvable ({(int)response.StatusCode}) et sa création est refusée " +
            $"({(int)reponseCreation.StatusCode}). Deux solutions : collez la clé service_role du projet, " +
            "ou créez le bucket à la main dans Supabase → Storage → New bucket (nom « sirius », public). " +
            $"Détail : {Shorten(detail.Length > 0 ? detail : body)}");
    }

    // ------------------------------------------------------------------
    // HTTP
    // ------------------------------------------------------------------

    private static HttpClient CreateClient(SupabaseSession session, TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        session.Apply(http);
        return http;
    }

    private static async Task<string> UploadAsync(
        HttpClient http,
        SupabaseSession session,
        string path,
        string file,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{session.BaseUrl}/storage/v1/object/{Bucket}/{path}")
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
                ? "La clé utilisée n'a pas le droit d'écrire : collez la clé service_role du projet (Project Settings → API)."
                : $"Le bucket « {Bucket} » doit exister et accepter l'écriture.";

            throw new InvalidOperationException(
                $"Envoi de « {Path.GetFileName(file)} » refusé ({(int)response.StatusCode}). {hint} Détail : {Shorten(body)}");
        }

        progress?.Report($"envoyé : {path}");

        return $"{session.BaseUrl}/storage/v1/object/public/{Bucket}/{path}";
    }

    /// <summary>Extrait le nom de colonne d'une erreur PostgREST « PGRST204 ».</summary>
    private static string? MissingColumn(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.Contains("PGRST204", StringComparison.OrdinalIgnoreCase))
            return null;

        var match = Regex.Match(body, @"Could not find the '([^']+)' column");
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

    private static string? Text(JsonObject row, string key)
        => row[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static double? Number(JsonObject row, string key)
        => row[key] is JsonValue value && value.TryGetValue<double>(out var number) ? number : null;

    private static bool Flag(JsonObject row, string key)
        => row[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static string Shorten(string? body)
        => string.IsNullOrWhiteSpace(body) ? "(aucun détail)" :
           body.Length > 300 ? body[..300] + "…" : body;
}
