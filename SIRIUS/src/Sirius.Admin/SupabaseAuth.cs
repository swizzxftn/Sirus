using System.Net.Http;

namespace Sirius.Admin;

/// <summary>
/// Session d'écriture vers le projet Supabase : l'atelier signe chaque requête
/// avec la clé fournie (clé <c>service_role</c> par défaut), exactement comme
/// l'exige Supabase pour écrire hors session utilisateur.
/// </summary>
public sealed class SupabaseSession
{
    public required string ProjectUrl { get; init; }

    /// <summary>Clé envoyée dans l'en-tête <c>apikey</c> (ici la même clé que le jeton).</summary>
    public required string AnonKey { get; init; }

    public required string AccessToken { get; init; }
    public required string RefreshToken { get; init; }
    public required DateTime ExpiresUtc { get; init; }
    /// <summary>Étiquette affichée dans l'atelier : rôle porté par la clé.</summary>
    public required string Email { get; init; }
    public string? UserId { get; init; }

    /// <summary>
    /// Avertissement affiché dès la saisie : la clé publique ne peut pas écrire
    /// le catalogue, inutile d'attendre l'erreur 403 pour le comprendre.
    /// </summary>
    public string? KeyWarning { get; init; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresUtc.AddMinutes(-1);

    public string BaseUrl => ProjectUrl.Trim().TrimEnd('/');

    /// <summary>
    /// En-têtes communs à toutes les requêtes : la clé en <c>apikey</c> et le
    /// même jeton en <c>Authorization</c>. C'est lui qui autorise l'écriture.
    /// </summary>
    public void Apply(HttpClient http)
    {
        http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", AnonKey);
        http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken);
    }
}

public static class SupabaseSessionFactory
{
    /// <summary>
    /// Construit la session à partir de la clé saisie dans l'atelier :
    /// la clé « service_role » (ou toute clé autorisée à écrire) sert à la
    /// fois d'<c>apikey</c> et de jeton <c>Authorization</c>. Les fichiers et
    /// les fiches sont donc écrits sur le serveur, jamais lus depuis le poste.
    /// </summary>
    public static SupabaseSession FromKey(string projectUrl, string key)
    {
        var baseUrl = (projectUrl ?? string.Empty).Trim().TrimEnd('/');

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("URL du projet Supabase invalide (elle doit commencer par https://).");

        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Collez la clé API du projet (Project Settings → API → service_role).");

        var raw = key.Trim();
        var role = RoleOf(raw);

        return new SupabaseSession
        {
            ProjectUrl = baseUrl,
            AnonKey = raw,
            AccessToken = raw,
            RefreshToken = string.Empty,
            ExpiresUtc = DateTime.MaxValue,
            Email = role ?? "clé inconnue",
            KeyWarning = role switch
            {
                "anon" or "authenticated" =>
                    $"Cette clé est la clé publique « {role} » : elle lit le catalogue mais ne peut pas " +
                    "l'écrire ni déposer de fichier (d'où l'erreur « row-level security policy »). " +
                    "Collez la clé « service_role » du projet (Project Settings → API → service_role).",
                null =>
                    "Cette clé n'expose pas de rôle lisible : vérifiez qu'il s'agit bien de la clé " +
                    "« service_role » du projet (Project Settings → API).",
                _ => null
            }
        };
    }

    /// <summary>Rôle porté par une clé : <c>anon</c> ou <c>service_role</c>.</summary>
    public static string? RoleOf(string? key)
    {
        var raw = (key ?? string.Empty).Trim();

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

            using var document = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(payload));
            return document.RootElement.TryGetProperty("role", out var role) ? role.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
