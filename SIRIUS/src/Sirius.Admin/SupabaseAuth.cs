using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace Sirius.Admin;

/// <summary>
/// Session d'un administrateur : le compte Supabase se connecte normalement
/// (e-mail + mot de passe) et le jeton obtenu porte l'identité de la personne.
/// Les droits d'écriture viennent des règles RLS du projet, jamais d'une clé
/// secrète recopiée dans l'atelier.
/// </summary>
public sealed class SupabaseSession
{
    public required string ProjectUrl { get; init; }

    /// <summary>Clé publique du projet (rôle <c>anon</c>) : elle ne donne aucun droit d'écriture.</summary>
    public required string AnonKey { get; init; }

    public required string AccessToken { get; init; }
    public required string RefreshToken { get; init; }
    public required DateTime ExpiresUtc { get; init; }
    public required string Email { get; init; }
    public string? UserId { get; init; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresUtc.AddMinutes(-1);

    public string BaseUrl => ProjectUrl.Trim().TrimEnd('/');

    /// <summary>
    /// En-têtes communs à toutes les requêtes : la clé publique en <c>apikey</c>
    /// et le jeton de la session en <c>Authorization</c>. C'est ce jeton qui
    /// permet aux politiques RLS de reconnaître l'administrateur.
    /// </summary>
    public void Apply(HttpClient http)
    {
        http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", AnonKey);
        http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken);
    }
}

public static class SupabaseAuth
{
    /// <summary>
    /// Connexion classique Supabase Auth. Lève une exception lisible en cas
    /// d'identifiants faux, de compte non confirmé ou de projet injoignable.
    /// </summary>
    public static async Task<SupabaseSession> SignInAsync(
        string projectUrl,
        string anonKey,
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = (projectUrl ?? string.Empty).Trim().TrimEnd('/');

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("URL du projet Supabase invalide (elle doit commencer par https://).");

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Renseignez l'adresse e-mail et le mot de passe du compte administrateur.");

        if (string.IsNullOrWhiteSpace(anonKey))
            throw new InvalidOperationException("Clé publique du projet absente.");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.TryAddWithoutValidation("apikey", anonKey);

        var payload = new JsonObject
        {
            ["email"] = email.Trim(),
            ["password"] = password
        };

        using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await http
            .PostAsync($"{baseUrl}/auth/v1/token?grant_type=password", content, cancellationToken)
            .ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var message = MessageOf(body);

            var detail = response.StatusCode == System.Net.HttpStatusCode.BadRequest &&
                         (message.Contains("Invalid login", StringComparison.OrdinalIgnoreCase) ||
                          message.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase))
                ? "Adresse e-mail ou mot de passe incorrect."
                : message.Contains("Email not confirmed", StringComparison.OrdinalIgnoreCase)
                    ? "Ce compte n'est pas confirmé : validez l'e-mail reçu, ou désactivez « Confirm email » dans Supabase."
                    : message;

            throw new InvalidOperationException($"Connexion refusée ({(int)response.StatusCode}) : {detail}");
        }

        var node = JsonNode.Parse(body)?.AsObject()
            ?? throw new InvalidOperationException("Réponse de connexion illisible.");

        var accessToken = node["access_token"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("Le serveur n'a pas renvoyé de jeton d'accès.");

        var expiresIn = node["expires_in"]?.GetValue<int>() ?? 3600;

        return new SupabaseSession
        {
            ProjectUrl = baseUrl,
            AnonKey = anonKey,
            AccessToken = accessToken!,
            RefreshToken = node["refresh_token"]?.GetValue<string>() ?? string.Empty,
            ExpiresUtc = DateTime.UtcNow.AddSeconds(expiresIn),
            Email = node["user"]?["email"]?.GetValue<string>() ?? email.Trim(),
            UserId = node["user"]?["id"]?.GetValue<string>()
        };
    }

    /// <summary>
    /// Vérifie que le compte connecté fait bien partie des administrateurs.
    /// La table <c>public.admins</c> est créée par supabase/installation.sql.
    /// </summary>
    public static async Task<bool> IsAdminAsync(SupabaseSession session, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(session.UserId))
            return false;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        session.Apply(http);

        using var response = await http
            .GetAsync($"{session.BaseUrl}/rest/v1/admins?select=user_id&user_id=eq.{session.UserId}", cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return false;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var array = JsonNode.Parse(body) as JsonArray;

        return array is { Count: > 0 };
    }

    private static string MessageOf(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "(aucun détail)";

        try
        {
            var node = JsonNode.Parse(body);
            var message = node?["msg"]?.GetValue<string>()
                          ?? node?["message"]?.GetValue<string>()
                          ?? node?["error_description"]?.GetValue<string>()
                          ?? node?["error"]?.GetValue<string>();

            if (!string.IsNullOrWhiteSpace(message))
                return message!;
        }
        catch
        {
            // Corps non JSON : on renvoie le texte brut.
        }

        return body.Length > 200 ? body[..200] + "…" : body;
    }
}
