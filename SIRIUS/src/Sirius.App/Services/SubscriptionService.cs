using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sirius.Core.Common;
using Sirius.Core.Configuration;
using Sirius.Core.Models;

namespace Sirius.App.Services;

/// <summary>
/// Abonnement adossé à Supabase : connexion e-mail / mot de passe via
/// l'authentification Supabase, puis lecture de la table <c>public.abonnements</c>
/// (ligne du seul utilisateur connecté, filtrée par les politiques RLS).
///
/// Le lancement des contenus est conditionné à un abonnement actif. La décision
/// finale reste côté serveur : la table n'est lisible que par son propriétaire,
/// et le contenu réellement protégé doit être servi en bucket privé.
/// </summary>
public sealed class SubscriptionService
{
    private readonly SettingsService _settings;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private bool _refreshing;

    public SubscriptionService(SettingsService settings)
    {
        _settings = settings;
    }

    public event EventHandler? Changed;

    private AppSettings Current => _settings.Current;

    /// <summary>Date de fin de l'abonnement (null si inconnue ou absent).</summary>
    public DateTime? EndsUtc => _settings.Current.SubscriptionEndUtc;

    /// <summary>Niveau d'abonnement en cours de validité : 0 = aucun, sinon 1 à 3.</summary>
    public int ActiveTier
        => HasActive ? Math.Clamp(_settings.Current.SubscriptionTier, 0, 3) : 0;

    /// <summary>Un abonnement de niveau N ouvre les contenus de niveau ≤ N.</summary>
    public bool CanLaunch(int requiredTier)
        => requiredTier <= 0 || ActiveTier >= requiredTier;

    public bool HasActive
        => Current.SubscriptionActive &&
           (!string.IsNullOrWhiteSpace(Current.SubscriptionUserId)) &&
           Current.SubscriptionCheckedUtc > DateTime.UtcNow.AddHours(-12);

    public bool IsSignedIn => !string.IsNullOrWhiteSpace(Current.SubscriptionAccessToken) ||
                              !string.IsNullOrWhiteSpace(Current.SubscriptionRefreshToken);

    public string Email => Current.SubscriptionEmail;

    public string StatusLabel
    {
        get
        {
            if (!IsSignedIn)
                return "Non connecté";

            if (!HasActive)
                return "Connecté — aucun abonnement actif";

            return ActiveTier switch
            {
                1 => "Niveau 1 — petits jeux",
                2 => "Niveau 2 — petits et moyens jeux",
                3 => "Niveau 3 — tous les jeux",
                _ => "Abonnement actif"
            };
        }
    }

    /// <summary>Crée un compte Supabase ; l'abonnement reste inactif jusqu'au paiement.</summary>
    public async Task<(bool Ok, string Message)> SignUpAsync(string email, string password)
    {
        email = (email ?? string.Empty).Trim();

        if (email.Length == 0 || (password ?? string.Empty).Length < 6)
            return (false, "E-mail requis et mot de passe d'au moins 6 caractères.");

        var body = new JsonObject
        {
            ["email"] = email,
            ["password"] = password
        };

        using var response = await SendAsync(
            HttpMethod.Post,
            $"{SiriusCloud.Url}/auth/v1/signup",
            body.ToJsonString(),
            bearer: null,
            simulateAnon: true).ConfigureAwait(false);

        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            AppLog.Write("compte", $"inscription refusée ({(int)response.StatusCode}) : {Shorten(text)}");
            return (false, "Inscription refusée : adresse déjà utilisée ou mot de passe trop faible.");
        }

        // Si la confirmation d'e-mail est désactivée, Supabase renvoie un jeton.
        if (ApplySession(text, email))
        {
            await VerifyAsync().ConfigureAwait(false);
            return (true, "Compte créé. Choisissez maintenant un niveau d'abonnement.");
        }

        return (true, "Compte créé. Vérifiez votre boîte mail pour confirmer l'adresse, puis connectez-vous.");
    }

    /// <summary>
    /// Ouvre un paiement SumUp pour le niveau demandé : la fonction de paiement
    /// crée le checkout côté serveur (montant du niveau, référence liée au compte)
    /// et renvoie l'URL hébergée à ouvrir dans le navigateur.
    /// </summary>
    public async Task<(bool Ok, string Url, string Message)> CreateCheckoutAsync(
        int level, CancellationToken cancellationToken = default)
    {
        level = Math.Clamp(level, 1, 3);

        if (!IsSignedIn)
            return (false, string.Empty, "Connectez-vous avant de souscrire un abonnement.");

        if (Current.SubscriptionExpiresUtc <= DateTime.UtcNow.AddMinutes(2))
            await TryRefreshAsync().ConfigureAwait(false);

        var token = Current.SubscriptionAccessToken;
        if (string.IsNullOrWhiteSpace(token))
            return (false, string.Empty, "Session expirée : reconnectez-vous.");

        try
        {
            var body = new JsonObject { ["niveau"] = level };

            using var response = await SendAsync(
                HttpMethod.Post,
                SiriusCloud.CheckoutUrl,
                body.ToJsonString(),
                token,
                simulateAnon: false).ConfigureAwait(false);

            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                AppLog.Write("paiement", $"checkout refusé ({(int)response.StatusCode}) : {Shorten(text)}");
                return (false, string.Empty, "Le paiement n'est pas disponible pour le moment.");
            }

            var node = JsonNode.Parse(text);
            var url = node?["url"]?.ToString();

            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
                return (false, string.Empty, "Le serveur de paiement n'a pas renvoyé d'adresse valide.");

            return (true, url!, "Paiement ouvert dans votre navigateur.");
        }
        catch (Exception ex)
        {
            AppLog.Error("paiement — création du checkout", ex);
            return (false, string.Empty, "Le serveur de paiement est injoignable.");
        }
    }

    /// <summary>Liens de paiement statiques (SumUp, etc.) par niveau, en secours.</summary>
    public async Task<Dictionary<int, string>> PaymentLinksAsync(CancellationToken cancellationToken = default)
    {
        var links = new Dictionary<int, string>();

        try
        {
            using var response = await SendAsync(
                HttpMethod.Get,
                $"{SiriusCloud.Url}/rest/v1/liens_paiement?select=niveau,url",
                body: null,
                bearer: null,
                simulateAnon: true).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return links;

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (JsonNode.Parse(json) is not JsonArray rows)
                return links;

            foreach (var row in rows.OfType<JsonObject>())
            {
                var level = row["niveau"]?.ToString();
                var url = row["url"]?.ToString();

                if (int.TryParse(level, out var parsed) && !string.IsNullOrWhiteSpace(url))
                    links[parsed] = url!;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("abonnement — liens de paiement", ex);
        }

        return links;
    }

    public async Task<(bool Ok, string Message)> SignInAsync(string email, string password)
    {
        email = (email ?? string.Empty).Trim();

        if (email.Length == 0 || string.IsNullOrWhiteSpace(password))
            return (false, "Renseignez votre e-mail et votre mot de passe.");

        var body = new JsonObject
        {
            ["email"] = email,
            ["password"] = password
        };

        using var response = await SendAsync(
            HttpMethod.Post,
            $"{SiriusCloud.Url}/auth/v1/token?grant_type=password",
            body.ToJsonString(),
            bearer: null,
            simulateAnon: true).ConfigureAwait(false);

        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            AppLog.Write("abonnement", $"connexion refusée ({(int)response.StatusCode}) : {Shorten(text)}");
            return (false, "Identifiants refusés. Vérifiez l'e-mail et le mot de passe.");
        }

        if (!ApplySession(text, email))
            return (false, "Réponse d'authentification illisible.");

        await VerifyAsync().ConfigureAwait(false);
        return (true, HasActive ? "Connexion réussie — abonnement actif." : "Connexion réussie, mais aucun abonnement actif.");
    }

    public void SignOut()
    {
        _settings.Update(s =>
        {
            s.SubscriptionEmail = string.Empty;
            s.SubscriptionAccessToken = string.Empty;
            s.SubscriptionRefreshToken = string.Empty;
            s.SubscriptionUserId = string.Empty;
            s.SubscriptionActive = false;
            s.SubscriptionTier = 0;
            s.SubscriptionEndUtc = null;
            s.SubscriptionCheckedUtc = DateTime.MinValue;
        });

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Relit l'état de l'abonnement auprès du serveur.</summary>
    public async Task<bool> VerifyAsync()
    {
        if (!IsSignedIn)
            return false;

        if (Current.SubscriptionExpiresUtc <= DateTime.UtcNow.AddMinutes(2))
            await TryRefreshAsync().ConfigureAwait(false);

        var token = Current.SubscriptionAccessToken;
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(Current.SubscriptionUserId))
            return false;

        try
        {
            using var response = await SendAsync(
                HttpMethod.Get,
                $"{SiriusCloud.Url}/rest/v1/abonnements?select=statut,fin,niveau&user_id=eq.{Current.SubscriptionUserId}",
                body: null,
                bearer: token,
                simulateAnon: true).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                AppLog.Write("abonnement", $"lecture impossible ({(int)response.StatusCode})");
                return HasActive;
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var (active, tier, end) = ReadSubscription(json);

            _settings.Update(s =>
            {
                s.SubscriptionActive = active;
                s.SubscriptionTier = tier;
                s.SubscriptionEndUtc = end;
                s.SubscriptionCheckedUtc = DateTime.UtcNow;
            });

            Changed?.Invoke(this, EventArgs.Empty);
            return active;
        }
        catch (Exception ex)
        {
            AppLog.Error("abonnement — vérification", ex);
            return HasActive;
        }
    }

    private static (bool Active, int Tier, DateTime? End) ReadSubscription(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            if (node is not JsonArray rows || rows.Count == 0)
                return (false, 0, null);

            foreach (var row in rows.OfType<JsonObject>())
            {
                var status = row["statut"]?.ToString();
                var end = row["fin"]?.ToString();
                var tierText = row["niveau"]?.ToString();

                var statusOk = string.Equals(status, "actif", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(status, "active", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(status, "premium", StringComparison.OrdinalIgnoreCase);

                var dateOk = true;
                if (DateTime.TryParse(end, out var endDate))
                    dateOk = endDate.ToUniversalTime() > DateTime.UtcNow;

                if (!statusOk || !dateOk)
                    continue;

                var tier = int.TryParse(tierText, out var parsed) ? parsed : 1;
                DateTime? endsAt = DateTime.TryParse(end, out var parsedEnd) ? parsedEnd.ToUniversalTime() : null;
                return (true, Math.Clamp(tier, 1, 3), endsAt);
            }

            return (false, 0, null);
        }
        catch
        {
            return (false, 0, null);
        }
    }

    private bool ApplySession(string json, string email)
    {
        try
        {
            var node = JsonNode.Parse(json) as JsonObject;
            if (node is null)
                return false;

            var access = node["access_token"]?.ToString();
            var refresh = node["refresh_token"]?.ToString();
            var expiresIn = 3600;

            if (node["expires_in"] is JsonValue value && value.TryGetValue<int>(out var parsed))
                expiresIn = parsed;

            var userId = node["user"]?["id"]?.ToString() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(access))
                return false;

            _settings.Update(s =>
            {
                s.SubscriptionEmail = email;
                s.SubscriptionAccessToken = access!;
                s.SubscriptionRefreshToken = refresh ?? string.Empty;
                s.SubscriptionUserId = userId;
                s.SubscriptionExpiresUtc = DateTime.UtcNow.AddSeconds(expiresIn);
            });

            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("abonnement — session", ex);
            return false;
        }
    }

    private async Task TryRefreshAsync()
    {
        if (_refreshing || string.IsNullOrWhiteSpace(Current.SubscriptionRefreshToken))
            return;

        _refreshing = true;
        try
        {
            var body = new JsonObject { ["refresh_token"] = Current.SubscriptionRefreshToken };

            using var response = await SendAsync(
                HttpMethod.Post,
                $"{SiriusCloud.Url}/auth/v1/token?grant_type=refresh_token",
                body.ToJsonString(),
                bearer: null,
                simulateAnon: true).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                SignOut();
                return;
            }

            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            ApplySession(text, Current.SubscriptionEmail);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string? body,
        string? bearer,
        bool simulateAnon)
    {
        var request = new HttpRequestMessage(method, url);

        // La clé publique du projet est nécessaire pour l'authentification ;
        // une fois connecté, c'est le jeton de session qui porte l'identité.
        request.Headers.TryAddWithoutValidation("apikey", SiriusCloud.AnonKey);

        if (!string.IsNullOrWhiteSpace(bearer))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        else if (simulateAnon)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SiriusCloud.AnonKey);

        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return _http.SendAsync(request);
    }

    private static string Shorten(string? text)
        => string.IsNullOrWhiteSpace(text) ? "(vide)" : text.Length > 220 ? text[..220] + "…" : text;
}
