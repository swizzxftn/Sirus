using System.IO;
using System.Net.Http;
using Sirius.Core.Models;

namespace Sirius.App.Services;

/// <summary>
/// Téléchargement HTTP direct : le fichier est récupéré tel quel depuis une URL
/// HTTPS (par exemple un fichier déposé sur Supabase Storage), sans passer par
/// le moteur BitTorrent. Utilisé quand une fiche du catalogue fournit
/// <c>file_url</c> au lieu d'un <c>.torrent</c>.
/// </summary>
public sealed class DirectDownloader : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Dictionary<Guid, CancellationTokenSource> _running = new();
    private readonly object _sync = new();

    /// <summary>Avancement (octets reçus, octets totaux, débit instantané).</summary>
    public event EventHandler<DirectProgress>? Progress;

    public bool IsRunning(Guid id)
    {
        lock (_sync)
            return _running.ContainsKey(id);
    }

    /// <summary>Lance le téléchargement ; la tâche retournée se termine avec le chemin du fichier.</summary>
    public Task<string> StartAsync(DownloadRecord record, string url, CancellationToken cancellationToken = default)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        lock (_sync)
        {
            Cancel(record.Id);
            _running[record.Id] = cts;
        }

        return Task.Run(() => RunAsync(record, url, cts.Token), CancellationToken.None);
    }

    public void Cancel(Guid id)
    {
        lock (_sync)
        {
            if (!_running.TryGetValue(id, out var cts))
                return;

            _running.Remove(id);
            try
            {
                cts.Cancel();
                cts.Dispose();
            }
            catch
            {
                // Annulation best-effort.
            }
        }
    }

    private async Task<string> RunAsync(DownloadRecord record, string url, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(record.SavePath);

        var fileName = FileNameFrom(url);
        var target = Path.Combine(record.SavePath, fileName);
        var partial = target + ".part";

        try
        {
            using var response = await _http
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? record.TotalBytes;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            long received = 0;

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var destination = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;

                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;

                    if (stopwatch.ElapsedMilliseconds >= 500)
                    {
                        var rate = received / Math.Max(1, stopwatch.ElapsedMilliseconds / 1000.0);
                        Progress?.Invoke(this, new DirectProgress(record.Id, received, total, (long)rate));
                        stopwatch.Restart();
                    }
                }
            }

            if (File.Exists(target))
                File.Delete(target);

            File.Move(partial, target);

            Progress?.Invoke(this, new DirectProgress(record.Id, received, received, 0));
            return target;
        }
        finally
        {
            lock (_sync)
            {
                if (_running.TryGetValue(record.Id, out var cts))
                {
                    _running.Remove(record.Id);
                    cts.Dispose();
                }
            }
        }
    }

    private static string FileNameFrom(string url)
    {
        try
        {
            var name = Path.GetFileName(new Uri(url).AbsolutePath);

            if (!string.IsNullOrWhiteSpace(name))
            {
                var decoded = Uri.UnescapeDataString(name);
                var clean = new string(decoded.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray());
                if (!string.IsNullOrWhiteSpace(clean))
                    return clean;
            }
        }
        catch
        {
            // Nom de repli ci-dessous.
        }

        return "fichier-sirius.bin";
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>Avancement d'un téléchargement direct.</summary>
public readonly record struct DirectProgress(Guid Id, long Received, long Total, long Rate);
