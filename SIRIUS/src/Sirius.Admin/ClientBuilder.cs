using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Sirius.Core.Models;

namespace Sirius.Admin;

/// <summary>
/// Fabrique la version client : copie les fiches dans les ressources du projet,
/// écrit le manifeste, puis lance <c>dotnet publish</c> pour produire un
/// exécutable unique contenant les fichiers choisis.
/// </summary>
public static class ClientBuilder
{
    public const string BundledRelativePath = @"src\Sirius.App\Assets\Bundled";

    public static string BundledDirectory(string projectRoot)
        => Path.Combine(projectRoot, "src", "Sirius.App", "Assets", "Bundled");

    public static string ClientProjectPath(string projectRoot)
        => Path.Combine(projectRoot, "src", "Sirius.App", "Sirius.App.csproj");

    public static bool LooksLikeSolution(string folder)
        => File.Exists(ClientProjectPath(folder));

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

    /// <summary>Lance la publication single-file et retourne le chemin de l'exécutable produit.</summary>
    public static async Task<string> PublishAsync(
        string projectRoot,
        string outputPath,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var project = ClientProjectPath(projectRoot);
        if (!File.Exists(project))
            throw new FileNotFoundException("Projet client introuvable.", project);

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
        progress?.Report("Publication en cours (compilation complète, 1 à 3 minutes)…");

        var startInfo = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = projectRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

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
            // Le dossier temporaire sera nettoyé par Windows.
        }

        return outputPath;
    }

    private static string Quote(string value) => $"\"{value}\"";
}
