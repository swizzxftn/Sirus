using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using Sirius.Core.Common;
using Sirius.Core.Configuration;

namespace Sirius.App.Services;

/// <summary>
/// Protège les exécutables téléchargés : un droit « refuser l'exécution » est
/// posé sur le fichier, si bien qu'un double-clic dans l'Explorateur renvoie un
/// refus d'accès. Seul SIRIUS peut lever ce droit, le temps de lancer le
/// programme, puis le remet en place à la fermeture.
///
/// Limite assumée : ce n'est pas un DRM. Le propriétaire du fichier peut
/// toujours rétablir les droits avec un outil système (icacls, panneau des
/// autorisations). C'est une barrière contre l'usage direct, pas une garantie
/// contre un utilisateur déterminé.
/// </summary>
public sealed class ContentVault
{
    private static readonly string[] ExecutableExtensions = { ".exe", ".bat", ".cmd", ".msi" };

    private readonly Dictionary<string, Process> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();

    public static bool IsExecutable(string path)
        => ExecutableExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Applique le refus d'exécution à tous les exécutables d'un dossier.</summary>
    public int ProtectFolder(string folder, IProgress<string>? progress = null)
    {
        if (!Directory.Exists(folder))
            return 0;

        var count = 0;

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (!IsExecutable(file))
                continue;

            if (Protect(file))
                count++;
        }

        if (count > 0)
            progress?.Report($"{count} exécutable(s) protégé(s) : lancement possible uniquement depuis SIRIUS.");

        return count;
    }

    /// <summary>Pose le refus d'exécution sur un fichier (idempotent).</summary>
    public bool Protect(string path)
    {
        try
        {
            if (!File.Exists(path))
                return false;

            var security = new FileSecurity(path, AccessControlSections.Access);
            var user = CurrentUser();

            if (HasDenyExecute(security, user))
                return false;

            // Exécution refusée, mais aussi écriture et suppression : le
            // binaire ne peut être ni lancé, ni modifié, ni déplacé ailleurs.
            security.AddAccessRule(new FileSystemAccessRule(
                user,
                FileSystemRights.ExecuteFile | FileSystemRights.Write | FileSystemRights.Delete,
                AccessControlType.Deny));

            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);
            Apply(path, security);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("protection exécutable", ex);
            return false;
        }
    }

    /// <summary>Retire le refus posé par SIRIUS (lancement, désinstallation).</summary>
    public bool Unprotect(string path)
    {
        try
        {
            if (!File.Exists(path))
                return false;

            var security = new FileSecurity(path, AccessControlSections.Access);
            var user = CurrentUser();
            var removed = false;

            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType == AccessControlType.Deny &&
                    rule.IdentityReference is SecurityIdentifier sid &&
                    sid == user &&
                    (rule.FileSystemRights.HasFlag(FileSystemRights.ExecuteFile) ||
                     rule.FileSystemRights.HasFlag(FileSystemRights.Write) ||
                     rule.FileSystemRights.HasFlag(FileSystemRights.Delete)))
                {
                    security.RemoveAccessRule(rule);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            Apply(path, security);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("déprotection exécutable", ex);
            return false;
        }
    }

    public bool IsProtected(string path)
    {
        try
        {
            if (!File.Exists(path))
                return false;

            var security = new FileSecurity(path, AccessControlSections.Access);
            return HasDenyExecute(security, CurrentUser());
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Lance un exécutable protégé : le refus est levé, le processus démarre,
    /// puis le refus est rétabli dès sa fermeture.
    /// </summary>
    public bool Launch(string path, out string message)
    {
        message = string.Empty;

        if (!File.Exists(path))
        {
            message = "Fichier introuvable.";
            return false;
        }

        if (!IsExecutable(path))
        {
            message = "Ce contenu ne contient pas de programme exécutable.";
            return false;
        }

        var wasProtected = Unprotect(path);

        try
        {
            var startInfo = new ProcessStartInfo(path)
            {
                WorkingDirectory = Path.GetDirectoryName(path) ?? AppPaths.Root,
                UseShellExecute = true
            };

            var process = Process.Start(startInfo);
            if (process is null)
                throw new InvalidOperationException("Le programme n'a pas démarré.");

            lock (_sync)
                _running[path] = process;

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                lock (_sync)
                    _running.Remove(path);

                if (wasProtected)
                    Protect(path);
            };

            message = Path.GetFileName(path);
            AppLog.Write("lancement", $"« {path} » démarré depuis SIRIUS.");
            return true;
        }
        catch (Exception ex)
        {
            if (wasProtected)
                Protect(path);

            message = ex.Message;
            AppLog.Error("lancement", ex);
            return false;
        }
    }

    /// <summary>
    /// Programme principal d'un contenu : le plus plausible d'abord (racine,
    /// puis sous-dossiers), en écartant les utilitaires classiques.
    /// </summary>
    public static string? FindLaunchExecutable(string folder)
    {
        if (!Directory.Exists(folder))
            return null;

        var candidates = new List<(string Path, int Depth, long Size)>();

        try
        {
            var root = new DirectoryInfo(folder);
            Walk(root, 0);

            void Walk(DirectoryInfo directory, int depth)
            {
                if (depth > 3)
                    return;

                try
                {
                    foreach (var file in directory.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
                    {
                        if (!IsExecutable(file.FullName))
                            continue;

                        var name = file.Name.ToLowerInvariant();
                        if (name.Contains("unins") || name.Contains("uninstall") || name.Contains("setup") ||
                            name.Contains("vcredist") || name.Contains("dxsetup") || name.Contains("crash") ||
                            name.Contains("report") || name.Contains("helper") || name.Contains("launcher_"))
                            continue;

                        candidates.Add((file.FullName, depth, file.Length));
                    }

                    foreach (var child in directory.EnumerateDirectories())
                        Walk(child, depth + 1);
                }
                catch
                {
                    // Dossier inaccessible : on ignore et on continue.
                }
            }
        }
        catch
        {
            return null;
        }

        return candidates
            .OrderBy(c => c.Depth)
            .ThenByDescending(c => c.Size)
            .Select(c => c.Path)
            .FirstOrDefault();
    }

    /// <summary>Désinstalle un contenu : droits rétablis, puis dossier supprimé.</summary>
    public bool Uninstall(string folder, out string message)
    {
        message = string.Empty;

        if (!Directory.Exists(folder) && !File.Exists(folder))
        {
            message = "Le dossier n'existe plus sur ce disque.";
            return true;
        }

        lock (_sync)
        {
            if (_running.Keys.Any(path => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            {
                message = "Fermez le jeu avant de le désinstaller.";
                return false;
            }
        }

        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    if (IsExecutable(file))
                        Unprotect(file);
                }

                Directory.Delete(folder, recursive: true);
            }

            AppLog.Write("désinstallation", $"« {folder} » supprimé.");
            message = "Contenu supprimé du disque.";
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("désinstallation", ex);
            message = "Suppression impossible : " + ex.Message;
            return false;
        }
    }

    /// <summary>Rétablit la protection à la fermeture de l'application.</summary>
    public void ProtectRunning()
    {
        List<string> paths;
        lock (_sync)
            paths = _running.Keys.ToList();

        foreach (var path in paths)
            Protect(path);
    }

    /// <summary>Exécutables présents dans un dossier de contenu.</summary>
    public static IReadOnlyList<string> ExecutablesIn(string folder)
    {
        if (!Directory.Exists(folder))
            return Array.Empty<string>();

        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
                .Where(IsExecutable)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static SecurityIdentifier CurrentUser()
        => WindowsIdentity.GetCurrent().User ?? new SecurityIdentifier(WellKnownSidType.WorldSid, null);

    private static bool HasDenyExecute(FileSecurity security, SecurityIdentifier user)
    {
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType == AccessControlType.Deny &&
                rule.FileSystemRights.HasFlag(FileSystemRights.ExecuteFile) &&
                rule.IdentityReference is SecurityIdentifier sid &&
                sid == user)
            {
                return true;
            }
        }

        return false;
    }

    private static void Apply(string path, FileSecurity security)
    {
        var info = new FileInfo(path);
        info.SetAccessControl(security);
    }
}
