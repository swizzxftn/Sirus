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

    /// <summary>Abonnement en cours de validité (cache local, revérifié au démarrage).</summary>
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

            if (HasActive)
                return "Abonnement actif";

            return "Connecté — abonnement inactif";
        }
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
                $"{SiriusCloud.Url}/rest/v1/abonnements?select=statut,fin&user_id=eq.{Current.SubscriptionUserId}",
                body: null,
                bearer: token,
                simulateAnon: true).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                AppLog.Write("abonnement", $"lecture impossible ({(int)response.StatusCode})");
                return HasActive;
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var active = IsActiveRow(json);

            _settings.Update(s =>
            {
                s.SubscriptionActive = active;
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

    private static bool IsActiveRow(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            if (node is not JsonArray rows || rows.Count == 0)
                return false;

            foreach (var row in rows.OfType<JsonObject>())
            {
                var status = row["statut"]?.ToString();
                var end = row["fin"]?.ToString();

                var statusOk = string.Equals(status, "actif", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(status, "active", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(status, "premium", StringComparison.OrdinalIgnoreCase);

                var dateOk = true;
                if (DateTime.TryParse(end, out var endDate))
                    dateOk = endDate.ToUniversalTime() > DateTime.UtcNow;

                if (statusOk && dateOk)
                    return true;
            }

            return false;
        }
        catch
        {
            return false;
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
