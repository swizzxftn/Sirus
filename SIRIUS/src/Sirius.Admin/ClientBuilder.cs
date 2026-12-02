using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Sirius.Core.Models;

namespace Sirius.Admin;

/// <summary>
/// Fabrique la version client : copie les fiches dans les ressources du projet,
/// écrit le manifeste, puis lance <c>dotnet publish</c> pour produire un
/// exécutable unique contenant les fichiers choisis.
///
/// Les sources du client sont embarquées dans SiriusAdmin.exe : l'atelier
/// fonctionne donc sur une machine où le dépôt n'a pas été cloné.
/// </summary>
public static class ClientBuilder
{
    public const string EmbeddedPrefix = "sirius-src/";

    public static string ClientProjectPath(string projectRoot)
        => Path.Combine(projectRoot, "src", "Sirius.App", "Sirius.App.csproj");

    public static string BundledDirectory(string projectRoot)
        => Path.Combine(projectRoot, "src", "Sirius.App", "Assets", "Bundled");

    /// <summary>
    /// Accepte le dossier du dépôt, ou son sous-dossier SIRIUS (archive ZIP de
    /// GitHub qui contient un dossier racine supplémentaire).
    /// </summary>
    public static bool LooksLikeSolution(string? folder)
        => ResolveRoot(folder) is not null;

    public static string? ResolveRoot(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return null;

        if (File.Exists(ClientProjectPath(folder)))
            return folder;

        var nested = Path.Combine(folder, "SIRIUS");
        if (File.Exists(ClientProjectPath(nested)))
            return nested;

        return null;
    }

    // ------------------------------------------------------------------
    // Sources
    // ------------------------------------------------------------------

    /// <summary>Réécrit l'arborescence des sources embarquées dans un dossier temporaire.</summary>
    public static string ExtractEmbeddedSources(IProgress<string>? progress = null)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var destination = Path.Combine(Path.GetTempPath(), $"sirius-src-{Guid.NewGuid():N}");
        Directory.CreateDirectory(destination);

        var count = 0;
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(EmbeddedPrefix, StringComparison.Ordinal))
                continue;

            // Les ressources sont nommées sirius-src/Sirius.App/... : on restitue
            // l'arborescence du dépôt (<racine>/src/Sirius.App/...) pour que les
            // références de projet entre Sirius.App, Sirius.Core et Sirius.Torrent
            // restent valides.
            var relative = name[EmbeddedPrefix.Length..].Replace('/', Path.DirectorySeparatorChar);
            var target = Path.Combine(destination, "src", relative);

            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
                continue;

            using var file = File.Create(target);
            stream.CopyTo(file);
            count++;
        }

        progress?.Report($"{count} fichier(s) de sources embarquées extraits dans {destination}");
        return destination;
    }

    // ------------------------------------------------------------------
    // Fiches
    // ------------------------------------------------------------------

    /// <summary>Écrit le manifeste et les fichiers dans les ressources du client.</summary>
    public static BundledCatalogManifest WriteAssets(string projectRoot, IReadOnlyList<AdminItem> items)
    {
        var bundleDir = BundledDirectory(projectRoot);
        Directory.CreateDirectory(bundleDir);

        foreach (var directory in Directory.GetDirectories(bundleDir))
            Directory.Delete(directory, recursive: true);

        foreach (var file in Directory.GetFiles(bundleDir))
        {
            if (!string.Equals(Path.GetFileName(file), ".gitkeep", StringComparison.OrdinalIgnoreCase))
                File.Delete(file);
        }

        var manifest = new BundledCatalogManifest { Brand = "SIRIUS" };
        var index = 0;

        foreach (var item in items.Where(i => i.IsValid))
        {
            index++;
            var slug = $"item-{index}";
            var folder = Path.Combine(bundleDir, slug);
            Directory.CreateDirectory(folder);

            var entry = new BundledCatalogEntry
            {
                Id = slug,
                Title = item.Title.Trim(),
                Category = item.Category?.Trim() ?? string.Empty,
                Description = item.Description?.Trim() ?? string.Empty,
                Featured = item.Featured
            };

            if (!string.IsNullOrWhiteSpace(item.CoverPath) && File.Exists(item.CoverPath))
            {
                var coverName = "cover" + Path.GetExtension(item.CoverPath).ToLowerInvariant();
                File.Copy(item.CoverPath, Path.Combine(folder, coverName), overwrite: true);
                entry.Cover = $"Assets/Bundled/{slug}/{coverName}";
            }

            if (!string.IsNullOrWhiteSpace(item.TorrentPath) && File.Exists(item.TorrentPath))
            {
                File.Copy(item.TorrentPath, Path.Combine(folder, "payload.torrent"), overwrite: true);
                entry.Torrent = $"Assets/Bundled/{slug}/payload.torrent";
            }

            manifest.Items.Add(entry);
        }

        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(bundleDir, "catalog.json"), json);

        return manifest;
    }

    // ------------------------------------------------------------------
    // Compilation
    // ------------------------------------------------------------------

    /// <summary>Vérifie la présence du SDK .NET et retourne sa version, ou null.</summary>
    public static string? DotnetVersion()
    {
        try
        {
            var startInfo = new ProcessStartInfo("dotnet", "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process is null)
                return null;

            var version = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(8000);
            return process.ExitCode == 0 && version.Length > 0 ? version : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Compile une version client. Si <paramref name="projectRoot"/> n'est pas un
    /// dépôt valide, les sources embarquées dans l'atelier sont utilisées.
    /// </summary>
    public static async Task<string> BuildAsync(
        string? projectRoot,
        IReadOnlyList<AdminItem> items,
        string outputPath,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var embedded = false;
        var root = ResolveRoot(projectRoot);

        if (root is null)
        {
            progress?.Report("Sources locales absentes : utilisation des sources embarquées dans SiriusAdmin.exe.");
            root = ExtractEmbeddedSources(progress);
            embedded = true;
        }
        else
        {
            progress?.Report($"Sources locales utilisées : {root}");
        }

        try
        {
            if (!File.Exists(ClientProjectPath(root!)))
                throw new InvalidOperationException(
                    $"Extraction incomplète des sources embarquées : {ClientProjectPath(root!)} est absent.");

            progress?.Report(string.Empty);
            progress?.Report("=== Préparation des ressources embarquées ===");

            var manifest = WriteAssets(root!, items);
            progress?.Report($"{manifest.Items.Count} fiche(s) prête(s) dans {BundledDirectory(root!)}");

            progress?.Report(string.Empty);
            progress?.Report("=== Compilation du client ===");

            return await PublishAsync(root!, outputPath, progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (embedded)
            {
                try
                {
                    Directory.Delete(root!, recursive: true);
                }
                catch
                {
                    // Le dossier temporaire sera nettoyé par Windows.
                }
            }
        }
    }

    /// <summary>Lance la publication single-file et retourne le chemin de l'exécutable produit.</summary>
    public static async Task<string> PublishAsync(
        string projectRoot,
        string outputPath,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var project = ClientProjectPath(projectRoot);
        if (!File.Exists(project))
            throw new FileNotFoundException(
                $"Projet client introuvable ({project}). L'extraction des sources embarquées est incomplète.", project);

        var publishDir = Path.Combine(Path.GetTempPath(), $"sirius-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(publishDir);

        var arguments = string.Join(' ',
            "publish", Quote(project),
            "-c Release",
            "-r win-x64",
            "--self-contained true",
            "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true",
            "-p:EnableCompressionInSingleFile=true",
            "-p:DebugType=None",
            "-p:DebugSymbols=false",
            "-o", Quote(publishDir));

        progress?.Report($"dotnet {arguments}");
        progress?.Report("Publication en cours (compilation complète : 1 à 3 minutes la première fois)…");

        var startInfo = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = projectRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };

        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                progress?.Report(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                progress?.Report("ERREUR : " + e.Data);
        };

        if (!process.Start())
            throw new InvalidOperationException("Impossible de démarrer dotnet.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"La compilation a échoué (code {process.ExitCode}). Consultez le journal.");

        var exe = Path.Combine(publishDir, "Sirius.exe");
        if (!File.Exists(exe))
            throw new FileNotFoundException("Sirius.exe n'a pas été produit.", exe);

        var targetDirectory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(targetDirectory))
            Directory.CreateDirectory(targetDirectory);

        File.Copy(exe, outputPath, overwrite: true);
        progress?.Report($"Client compilé : {outputPath} ({new FileInfo(outputPath).Length / 1024 / 1024} Mo)");

        try
        {
            Directory.Delete(publishDir, recursive: true);
        }
        catch
        {
            // Nettoyage best-effort.
        }

        return outputPath;
    }

    private static string Quote(string value) => $"\"{value}\"";
}
