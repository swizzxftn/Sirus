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
                1 => TierNames.Label(1),
                2 => TierNames.Label(2),
                3 => TierNames.Label(3),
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

    /// <summary>Liens de paiement SumUp par niveau, lus dans public.liens_paiement.</summary>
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
                var code = (int)response.StatusCode;

                // 400 / 401 / 403 : le jeton est réellement invalide, il faut se reconnecter.
                // Toute autre réponse (réseau capricieux, 429, 5xx, coupure) ne doit PAS
                // déconnecter : la session est conservée et retentée plus tard.
                if (code is 400 or 401 or 403)
                {
                    AppLog.Write("abonnement", $"jeton de rafraîchissement refusé ({code}) : reconnexion nécessaire");
                    SignOut();
                }
                else
                {
                    AppLog.Write("abonnement", $"rafraîchissement indisponible ({code}) : session conservée");
                }

                return;
            }

            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            ApplySession(text, Current.SubscriptionEmail);
        }
        catch (Exception ex)
        {
            // Panne réseau au démarrage : on garde la session enregistrée.
            AppLog.Error("abonnement — rafraîchissement", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    // ------------------------------------------------------------------
    //  Connexion d'un ordinateur par QR code
    //  Le téléphone, déjà connecté, scanne le code affiché ici et dépose sa
    //  session dans public.sirus_paires ; ce PC la récupère, l'applique puis
    //  efface la demande. Aucun mot de passe n'est tapé.
    // ------------------------------------------------------------------
    private const string AlphabetQr = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>Code de la demande en cours (null si aucune).</summary>
    public string? QrCode { get; private set; }

    /// <summary>Crée une demande d'appairage et renvoie son code.</summary>
    public async Task<(bool Ok, string Code, string Message)> StartQrRequestAsync()
    {
        var code = NouveauCodeQr();
        var body = new JsonObject
        {
            ["code"] = code,
            ["etat"] = "attente"
        };

        try
        {
            using var response = await SendAsync(
                HttpMethod.Post,
                $"{SiriusCloud.Url}/rest/v1/sirus_paires",
                body.ToJsonString(),
                bearer: null,
                simulateAnon: true,
                prefer: "return=minimal").ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                AppLog.Write("qr", $"demande refusée ({(int)response.StatusCode}) : {Shorten(await response.Content.ReadAsStringAsync().ConfigureAwait(false))}");
                return (false, string.Empty,
                    "La connexion par QR code n'est pas encore activée sur le serveur (section 14 du fichier SQL).");
            }

            QrCode = code;
            return (true, code, "Scannez le code avec l'appareil photo de votre téléphone.");
        }
        catch (Exception ex)
        {
            AppLog.Error("qr — demande", ex);
            return (false, string.Empty, "Réseau indisponible : réessayez dans un instant.");
        }
    }

    /// <summary>
    /// Attend que le téléphone autorise la demande, puis applique la session.
    /// Le code ne vaut que deux minutes.
    /// </summary>
    public async Task<(bool Ok, string Message)> WaitQrSessionAsync(
        string code,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
            return (false, "Aucune demande en cours.");

        var limite = DateTime.UtcNow.AddSeconds(120);

        while (DateTime.UtcNow < limite)
        {
            if (cancellationToken.IsCancellationRequested)
                return (false, "Connexion annulée.");

            try
            {
                using var response = await SendAsync(
                    HttpMethod.Get,
                    $"{SiriusCloud.Url}/rest/v1/sirus_paires?select=etat,acces,rafraichissement&code=eq.{code}",
                    body: null,
                    bearer: null,
                    simulateAnon: true).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var (prete, acces, rafraichissement) = LireDemandeQr(json);

                    if (prete && !string.IsNullOrWhiteSpace(acces))
                    {
                        await EffacerDemandeQrAsync(code).ConfigureAwait(false);
                        QrCode = null;

                        if (await AppliquerSessionQrAsync(acces!, rafraichissement ?? string.Empty).ConfigureAwait(false))
                            return (true, "Connexion par QR code réussie.");

                        return (false, "Session refusée : créez un nouveau code.");
                    }
                }
                else if ((int)response.StatusCode == 404 || (int)response.StatusCode == 400)
                {
                    return (false, "La connexion par QR code n'est pas encore activée sur le serveur.");
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("qr — attente", ex);
            }

            var reste = (int)Math.Max(0, (limite - DateTime.UtcNow).TotalSeconds);
            progress?.Invoke($"En attente du téléphone… {reste / 60}:{reste % 60:00}");

            try
            {
                await Task.Delay(1500, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return (false, "Connexion annulée.");
            }
        }

        QrCode = null;
        return (false, "Code expiré. Cliquez à nouveau pour en créer un.");
    }

    /// <summary>Annule la demande en cours et efface la ligne côté serveur.</summary>
    public async Task CancelQrRequestAsync()
    {
        var code = QrCode;
        QrCode = null;

        if (!string.IsNullOrWhiteSpace(code))
            await EffacerDemandeQrAsync(code!).ConfigureAwait(false);
    }

    /// <summary>Applique une session obtenue par QR code : jetons, profil, abonnement.</summary>
    private async Task<bool> AppliquerSessionQrAsync(string acces, string rafraichissement)
    {
        var userId = string.Empty;
        var email = string.Empty;

        try
        {
            using var response = await SendAsync(
                HttpMethod.Get,
                $"{SiriusCloud.Url}/auth/v1/user",
                body: null,
                bearer: acces,
                simulateAnon: false).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (JsonNode.Parse(json) is JsonObject profil)
                {
                    userId = profil["id"]?.ToString() ?? string.Empty;
                    email = profil["email"]?.ToString() ?? string.Empty;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("qr — profil", ex);
        }

        if (string.IsNullOrWhiteSpace(userId))
            return false;

        _settings.Update(s =>
        {
            s.SubscriptionEmail = email;
            s.SubscriptionAccessToken = acces;
            s.SubscriptionRefreshToken = rafraichissement;
            s.SubscriptionUserId = userId;
            s.SubscriptionExpiresUtc = DateTime.UtcNow.AddSeconds(3600);
        });

        Changed?.Invoke(this, EventArgs.Empty);
        await VerifyAsync().ConfigureAwait(false);
        return true;
    }

    private async Task EffacerDemandeQrAsync(string code)
    {
        try
        {
            using var response = await SendAsync(
                HttpMethod.Delete,
                $"{SiriusCloud.Url}/rest/v1/sirus_paires?code=eq.{code}",
                body: null,
                bearer: null,
                simulateAnon: true,
                prefer: "return=minimal").ConfigureAwait(false);

            _ = response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            AppLog.Error("qr — effacement", ex);
        }
    }

    private static (bool Prete, string? Acces, string? Rafraichissement) LireDemandeQr(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonArray rows || rows.Count == 0)
                return (false, null, null);

            var ligne = rows[0] as JsonObject;
            if (ligne is null)
                return (false, null, null);

            var etat = ligne["etat"]?.ToString();
            return (string.Equals(etat, "prete", StringComparison.OrdinalIgnoreCase),
                    ligne["acces"]?.ToString(),
                    ligne["rafraichissement"]?.ToString());
        }
        catch
        {
            return (false, null, null);
        }
    }

    private static string NouveauCodeQr()
    {
        var octets = new byte[8];
        System.Security.Cryptography.RandomNumberGenerator.Fill(octets);

        var sb = new StringBuilder(8);
        foreach (var octet in octets)
            sb.Append(AlphabetQr[octet % AlphabetQr.Length]);

        return sb.ToString();
    }

    private Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string? body,
        string? bearer,
        bool simulateAnon,
        string? prefer = null)
    {
        var request = new HttpRequestMessage(method, url);

        if (!string.IsNullOrWhiteSpace(prefer))
            request.Headers.TryAddWithoutValidation("Prefer", prefer);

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
