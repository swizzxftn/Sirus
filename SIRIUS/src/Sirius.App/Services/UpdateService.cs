using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Sirius.App.Configuration;
using Sirius.Core.Common;
using Sirius.Core.Configuration;
using Sirius.Core.Models;

namespace Sirius.App.Services;

public enum UpdatePhase
{
    /// <summary>Rien à signaler : version à jour ou vérification pas encore lancée.</summary>
    Inactive,
    Verification,
    Telechargement,
    /// <summary>Le fichier est prêt : il remplacera l'exécutable à la fermeture.</summary>
    Prete,
    Echec
}

/// <summary>
/// Mise à jour automatique, à la manière de Discord : l'application vérifie au
/// démarrage, télécharge en arrière-plan, puis remplace son propre exécutable
/// quand elle se ferme. Le client n'a rien à faire — au pire il redémarre.
///
/// Source : la table <c>public.versions</c> du projet Supabase, qui contient
/// l'adresse du fichier et son empreinte SHA-256. Si elle est vide ou absente,
/// on retombe sur les releases GitHub (valable quand le dépôt est public).
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const string Depot = "swizzxftn/SiriuS";

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _verrou = new(1, 1);
    private bool _disposed;

    public UpdateService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SIRUS", VersionActuelle));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public event EventHandler? Changed;

    public UpdatePhase Phase { get; private set; } = UpdatePhase.Inactive;

    public string VersionDisponible { get; private set; } = string.Empty;

    public string Detail { get; private set; } = string.Empty;

    /// <summary>Progression du téléchargement, de 0 à 1.</summary>
    public double Progression { get; private set; }

    /// <summary>Version de l'application en cours d'exécution, ex. « 2.10.42 ».</summary>
    public static string VersionActuelle => AppInfo.VersionCompilee;

    /// <summary>Version publiée, sans le numéro de compilation : « 2.10 ».</summary>
    public static string VersionPubliee => AppInfo.Version;

    public bool EstPrete => Phase == UpdatePhase.Prete;

    /// <summary>Dossier où le nouvel exécutable attend son installation.</summary>
    public static string Dossier => Path.Combine(AppPaths.Root, "maj");

    /// <summary>Fichier téléchargé, prêt à remplacer l'exécutable courant.</summary>
    public static string FichierPret => Path.Combine(Dossier, "Sirius.exe");

    private static string FichierEtat => Path.Combine(Dossier, "etat.json");

    /// <summary>Vérifie puis télécharge en silence. Ne lève jamais d'exception.</summary>
    public async Task DemarrerAsync()
    {
        if (Phase is UpdatePhase.Telechargement or UpdatePhase.Prete)
            return;

        var acquis = false;
        await _verrou.WaitAsync().ConfigureAwait(false);
        acquis = true;

        try
        {
            Phase = UpdatePhase.Verification;
            Detail = "Recherche d’une nouvelle version…";
            Annoncer();

            var candidat = await ChercherSurSupabaseAsync().ConfigureAwait(false)
                           ?? await ChercherSurGithubAsync().ConfigureAwait(false);

            if (candidat is null)
            {
                Phase = UpdatePhase.Inactive;
                Detail = string.Empty;
                Annoncer();
                return;
            }

            if (!EstPlusRecente(candidat.Version, VersionActuelle))
            {
                Phase = UpdatePhase.Inactive;
                Detail = string.Empty;
                Annoncer();
                AppLog.Write("mise à jour", $"à jour ({VersionActuelle})");
                return;
            }

            VersionDisponible = candidat.Version;
            Phase = UpdatePhase.Telechargement;
            Detail = $"Téléchargement de la version {candidat.Version}…";
            Progression = 0;
            Annoncer();

            Directory.CreateDirectory(Dossier);
            var temporaire = FichierPret + ".part";

            await TelechargerAsync(candidat, temporaire).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(candidat.Sha256) && !EmpreinteValide(temporaire, candidat.Sha256!))
            {
                File.Delete(temporaire);
                Phase = UpdatePhase.Echec;
                Detail = "Le fichier téléchargé est incomplet — nouvelle tentative au prochain démarrage.";
                Annoncer();
                AppLog.Write("mise à jour", "empreinte SHA-256 incorrecte, téléchargement abandonné");
                return;
            }

            if (File.Exists(FichierPret))
                File.Delete(FichierPret);

            File.Move(temporaire, FichierPret);

            File.WriteAllText(FichierEtat, JsonSerializer.Serialize(new EtatMaj
            {
                Version = candidat.Version,
                Url = candidat.Url,
                FinaliseLe = DateTime.UtcNow
            }));

            Phase = UpdatePhase.Prete;
            Progression = 1;
            Detail = $"Version {candidat.Version} prête — elle s’installera à la fermeture.";
            Annoncer();
            AppLog.Write("mise à jour", $"{candidat.Version} téléchargée ({new FileInfo(FichierPret).Length / 1048576} Mo)");
        }
        catch (Exception ex)
        {
            Phase = UpdatePhase.Echec;
            Detail = "Mise à jour impossible pour le moment.";
            Annoncer();
            AppLog.Error("mise à jour", ex);
        }
        finally
        {
            if (acquis)
                _verrou.Release();
        }
    }

    /// <summary>
    /// Vérification demandée par l'utilisateur (bouton « Vérifier les mises à
    /// jour »). Renvoie une phrase prête à afficher, dans tous les cas.
    /// </summary>
    public async Task<string> VerifierMaintenantAsync()
    {
        if (Phase == UpdatePhase.Echec)
            Phase = UpdatePhase.Inactive;

        await DemarrerAsync().ConfigureAwait(false);

        return Phase switch
        {
            UpdatePhase.Prete => $"Version {VersionDisponible} prête : elle s’installera quand vous fermerez SIRIUS.",
            UpdatePhase.Telechargement => $"Version {VersionDisponible} en cours de téléchargement — vous pouvez continuer à jouer.",
            UpdatePhase.Verification => "Vérification en cours…",
            UpdatePhase.Echec => "Vérification impossible pour le moment — réessayez plus tard.",
            _ => $"Vous avez la dernière version ({VersionActuelle})."
        };
    }

    private void Annoncer()
        => System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => Changed?.Invoke(this, EventArgs.Empty)));

    // ------------------------------------------------------------------
    // Sources
    // ------------------------------------------------------------------

    private sealed record Candidat(string Version, string Url, string? Sha256);

    private sealed class EtatMaj
    {
        public string Version { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public DateTime FinaliseLe { get; set; }
    }

    /// <summary>Table <c>versions</c> du projet Supabase : source principale.</summary>
    private async Task<Candidat?> ChercherSurSupabaseAsync()
    {
        try
        {
            using var requete = new HttpRequestMessage(HttpMethod.Get,
                $"{SiriusCloud.Url}/rest/v1/versions?select=version,url,sha256&order=publie_le.desc&limit=1");

            requete.Headers.TryAddWithoutValidation("apikey", SiriusCloud.AnonKey);
            requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SiriusCloud.AnonKey);

            using var reponse = await _http.SendAsync(requete).ConfigureAwait(false);
            if (!reponse.IsSuccessStatusCode)
                return null;

            var json = await reponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
                return null;

            var ligne = document.RootElement[0];
            var version = Texte(ligne, "version");
            var url = Texte(ligne, "url");

            if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(url))
                return null;

            return new Candidat(version!.Trim(), url!.Trim(), Texte(ligne, "sha256")?.Trim());
        }
        catch (Exception ex)
        {
            AppLog.Write("mise à jour", $"Supabase indisponible : {ex.Message}");
            return null;
        }
    }

    /// <summary>Releases GitHub : filet de sécurité quand le dépôt est public.</summary>
    private async Task<Candidat?> ChercherSurGithubAsync()
    {
        try
        {
            using var reponse = await _http
                .GetAsync($"https://api.github.com/repos/{Depot}/releases/latest")
                .ConfigureAwait(false);

            if (!reponse.IsSuccessStatusCode)
                return null;

            var json = await reponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);
            var racine = document.RootElement;

            var etiquette = Texte(racine, "tag_name") ?? string.Empty;
            var version = etiquette.Replace("sirius-v", string.Empty, StringComparison.OrdinalIgnoreCase)
                                   .Replace("v", string.Empty, StringComparison.OrdinalIgnoreCase)
                                   .Trim();

            if (!racine.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                return null;

            foreach (var asset in assets.EnumerateArray())
            {
                if (!string.Equals(Texte(asset, "name"), "Sirius.exe", StringComparison.OrdinalIgnoreCase))
                    continue;

                var url = Texte(asset, "browser_download_url");
                if (!string.IsNullOrWhiteSpace(url))
                    return new Candidat(version, url!, null);
            }

            return null;
        }
        catch (Exception ex)
        {
            AppLog.Write("mise à jour", $"GitHub indisponible : {ex.Message}");
            return null;
        }
    }

    private static string? Texte(JsonElement element, string nom)
        => element.TryGetProperty(nom, out var valeur) && valeur.ValueKind == JsonValueKind.String
            ? valeur.GetString()
            : null;

    // ------------------------------------------------------------------
    // Téléchargement
    // ------------------------------------------------------------------

    private async Task TelechargerAsync(Candidat candidat, string destination)
    {
        using var reponse = await _http
            .GetAsync(candidat.Url, HttpCompletionOption.ResponseHeadersRead)
            .ConfigureAwait(false);

        reponse.EnsureSuccessStatusCode();

        var total = reponse.Content.Headers.ContentLength ?? 0;
        var memoire = 0L;

        await using (var source = await reponse.Content.ReadAsStreamAsync().ConfigureAwait(false))
        await using (var cible = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var tampon = new byte[81920];
            int lus;

            while ((lus = await source.ReadAsync(tampon).ConfigureAwait(false)) > 0)
            {
                await cible.WriteAsync(tampon.AsMemory(0, lus)).ConfigureAwait(false);
                memoire += lus;

                if (total > 0)
                {
                    Progression = Math.Clamp((double)memoire / total, 0, 1);
                    Detail = $"Téléchargement de la version {candidat.Version} — {(int)(Progression * 100)} %";
                    Annoncer();
                }
            }
        }
    }

    private static bool EmpreinteValide(string fichier, string attendue)
    {
        using var flux = File.OpenRead(fichier);
        var empreinte = Convert.ToHexString(SHA256.HashData(flux));
        return string.Equals(empreinte, attendue.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase);
    }

    public static bool EstPlusRecente(string candidate, string actuelle)
        => VersionTexte.EstPlusRecente(candidate, actuelle);

    // ------------------------------------------------------------------
    // Installation
    // ------------------------------------------------------------------

    /// <summary>
    /// En fermant l'application, remplace l'exécutable par la version téléchargée.
    /// Le remplacement se fait après la sortie du processus : on passe par un
    /// petit script qui attend la fin de SIRIUS puis copie le fichier.
    /// </summary>
    public static void AppliquerALaFermeture() => LancerRemplacement(relancer: false);

    /// <summary>Redémarre immédiatement sur la nouvelle version.</summary>
    public void InstallerEtRedemarrer()
    {
        if (!EstPrete)
            return;

        Phase = UpdatePhase.Inactive;
        LancerRemplacement(relancer: true);
    }

    /// <summary>Évite de lancer deux scripts de remplacement concurrents.</summary>
    private static bool _remplacementProgramme;

    private static void LancerRemplacement(bool relancer)
    {
        try
        {
            if (_remplacementProgramme)
                return;

            if (!File.Exists(FichierPret))
                return;

            _remplacementProgramme = true;

            var cible = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(cible) || !File.Exists(cible))
            {
                AppLog.Write("mise à jour", "exécutable introuvable, installation reportée");
                return;
            }

            var pid = Environment.ProcessId;
            var script = Path.Combine(Path.GetTempPath(), $"sirus-maj-{Guid.NewGuid():N}.cmd");

            var lignes = new List<string>
            {
                "@echo off",
                "setlocal",
                ":attente",
                $"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul",
                "if not errorlevel 1 (",
                "  timeout /t 1 /nobreak >nul",
                "  goto attente",
                ")",
                "timeout /t 1 /nobreak >nul",
                $"copy /y \"{FichierPret}\" \"{cible}\" >nul"
            };

            if (relancer)
                lignes.Add($"start \"\" \"{cible}\"");

            lignes.Add($"del \"{FichierEtat}\" >nul 2>nul");
            lignes.Add("del \"%~f0\" >nul 2>nul");

            File.WriteAllLines(script, lignes);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{script}\"\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            AppLog.Write("mise à jour", relancer ? "installation et redémarrage" : "installation à la fermeture");
        }
        catch (Exception ex)
        {
            AppLog.Error("mise à jour — installation", ex);
        }
    }

    /// <summary>Vrai si un fichier téléchargé attend d'être installé.</summary>
    public static bool MiseAJourEnAttente()
    {
        try { return File.Exists(FichierPret); }
        catch { return false; }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _http.Dispose();
        _verrou.Dispose();
    }
}
