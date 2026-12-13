using System.IO;
using Sirius.Core.Common;

namespace Sirius.App.Services;

/// <summary>
/// Le raccourci du Bureau.
///
/// SIRIUS est portable : il n'y a pas d'installateur, donc rien ne venait
/// jusqu'ici poser une icône sur le Bureau. Au premier démarrage, l'application
/// s'y inscrit elle-même, comme n'importe quel logiciel installé, puis met le
/// raccourci à jour si l'exécutable a été déplacé.
///
/// Rien n'est écrit ailleurs : le fichier est créé dans le dossier Bureau de
/// l'utilisateur courant, sans droit administrateur. Un échec (Bureau
/// redirigé, script hôte absent) n'empêche jamais l'application de démarrer.
/// </summary>
public static class DesktopShortcut
{
    public const string NomRaccourci = "SIRIUS.lnk";

    /// <summary>Dossier Bureau de l'utilisateur courant.</summary>
    public static string DossierBureau => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    /// <summary>Chemin complet du raccourci.</summary>
    public static string Chemin => Path.Combine(DossierBureau, NomRaccourci);

    public static bool Existe => File.Exists(Chemin);

    /// <summary>
    /// Crée le raccourci s'il manque, et le réécrit s'il ne pointe plus vers
    /// l'exécutable courant. Renvoie vrai quand un raccourci a été écrit.
    /// </summary>
    public static bool Ensure()
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                return false;

            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                return false;

            // Déjà correct ? On ne réécrit pas le fichier pour rien.
            if (Existe && Cible() is { Length: > 0 } cible &&
                string.Equals(Path.GetFullPath(cible), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.IsNullOrWhiteSpace(DossierBureau) || !Directory.Exists(DossierBureau))
                return false;

            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null)
                return false;

            var instance = Activator.CreateInstance(type);
            if (instance is null)
                return false;

            dynamic shell = instance;
            dynamic lien = shell.CreateShortcut(Chemin);
            lien.TargetPath = exe;
            lien.WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty;
            lien.IconLocation = exe + ",0";
            lien.Description = "SIRIUS — Your downloads. Your universe.";
            lien.WindowStyle = 1;
            lien.Save();

            AppLog.Write("raccourci", $"Bureau : {Chemin} → {exe}");
            return true;
        }
        catch (Exception ex)
        {
            // Jamais bloquant : le Bureau peut être en lecture seule.
            AppLog.Write("raccourci", $"Bureau non écrit : {ex.Message}");
            return false;
        }
    }

    /// <summary>Cible actuelle du raccourci, ou chaîne vide s'il est illisible.</summary>
    private static string Cible()
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null)
                return string.Empty;

            var instance = Activator.CreateInstance(type);
            if (instance is null)
                return string.Empty;

            dynamic shell = instance;
            dynamic lien = shell.CreateShortcut(Chemin);
            return (string?)lien.TargetPath ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
