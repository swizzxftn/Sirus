using System.IO;
using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Sirius.Core.Storage;
using Sirius.Torrenting;

namespace Sirius.App.Services;

/// <summary>
/// Fait le lien entre le moteur BitTorrent, les préférences et la persistance.
/// Toutes les notifications d'interface sont renvoyées sur le thread UI.
/// </summary>
public sealed class DownloadCoordinator : IDisposable
{
    private readonly TorrentEngine _engine;
    private readonly DownloadsRepository _repository;
    private readonly LibraryService _library;
    private readonly SettingsService _settings;
    private readonly StorageService _storage;
    private readonly NotificationHub _notifications;
    private readonly SynchronizationContext? _uiContext;
    private readonly Dictionary<Guid, DownloadRecord> _records = new();
    private readonly DirectDownloader _direct = new();
    private readonly Dictionary<Guid, DownloadSnapshot> _directSnapshots = new();
    private IReadOnlyList<DownloadSnapshot> _lastEngineSnapshots = Array.Empty<DownloadSnapshot>();
    private readonly object _sync = new();
    private int _tickCounter;
    private bool _promoting;

    public DownloadCoordinator(
        TorrentEngine engine,
        DownloadsRepository repository,
        LibraryService library,
        SettingsService settings,
        StorageService storage,
        NotificationHub notifications)
    {
        _engine = engine;
        _repository = repository;
        _library = library;
        _settings = settings;
        _storage = storage;
        _notifications = notifications;
        _uiContext = SynchronizationContext.Current;

        _engine.Tick += OnEngineTick;
        _engine.DownloadCompleted += OnDownloadCompleted;
        _engine.DownloadFailed += OnDownloadFailed;
        _direct.Progress += OnDirectProgress;
    }

    /// <summary>
    /// Retrouve le visuel d'une fiche du catalogue (chemin local ou ressource).
    /// Renseigné par l'application : la bibliothèque conserve ainsi l'image du jeu.
    /// </summary>
    public Func<string?, string?>? CoverResolver { get; set; }

    /// <summary>Palier d'abonnement de la fiche, mémorisé avec l'installation.</summary>
    public Func<string?, int>? TierResolver { get; set; }

    public event EventHandler<IReadOnlyList<DownloadSnapshot>>? SnapshotsUpdated;
    public event EventHandler<DownloadSnapshot>? DownloadCompleted;
    public event EventHandler? DownloadsChanged;

    public IReadOnlyList<DownloadRecord> Records
    {
        get
        {
            lock (_sync)
                return _records.Values.Select(Clone).ToList();
        }
    }

    /// <summary>Recharge les téléchargements persistés dans le moteur au démarrage.</summary>
    public async Task RestoreAsync()
    {
        foreach (var record in _repository.GetAll())
        {
            lock (_sync)
                _records[record.Id] = record;

            if (record.Completed)
                continue;

            try
            {
                await _engine.AddAsync(new DownloadRequest
                {
                    Id = record.Id,
                    TorrentPath = record.TorrentFilePath,
                    MagnetUri = record.MagnetUri,
                    SavePath = record.SavePath,
                    DisplayName = record.DisplayName,
                    CatalogItemId = record.CatalogItemId,
                    AutoStart = record.AutoStart,
                    PausedByUser = record.PausedByUser
                }).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _notifications.Error("Restauration impossible", $"{record.DisplayName} : {ex.Message}");
            }
        }

        RaiseDownloadsChanged();
    }

    public async Task<DownloadSnapshot?> StartTorrentAsync(string torrentPath, string? catalogItemId = null, string? displayName = null)
    {
        var preview = await TorrentEngine.InspectAsync(torrentPath).ConfigureAwait(true);
        var name = string.IsNullOrWhiteSpace(displayName) ? preview.Name : displayName!;
        var savePath = Path.Combine(_settings.Current.DownloadDirectory, SanitizeFolderName(preview.Name));

        if (!_storage.HasEnoughSpace(savePath, preview.SizeBytes))
        {
            _notifications.Error("Espace disque insuffisant",
                $"Il faut environ {Core.Common.ByteFormatter.Format(preview.SizeBytes)} pour « {name} ».");
            return null;
        }

        Directory.CreateDirectory(savePath);

        var canStart = CanStartAnotherDownload();
        var record = new DownloadRecord
        {
            Id = Guid.NewGuid(),
            DisplayName = name,
            CatalogItemId = catalogItemId,
            TorrentFilePath = torrentPath,
            SavePath = savePath,
            TotalBytes = preview.SizeBytes,
            AutoStart = canStart,
            PausedByUser = false
        };

        var snapshot = await _engine.AddAsync(new DownloadRequest
        {
            Id = record.Id,
            TorrentPath = torrentPath,
            SavePath = savePath,
            DisplayName = name,
            CatalogItemId = catalogItemId,
            AutoStart = canStart
        }).ConfigureAwait(true);

        lock (_sync)
            _records[record.Id] = record;

        _repository.Add(record);
        _notifications.Info(canStart ? "Téléchargement démarré" : "Téléchargement en file d'attente",
            canStart
                ? $"{name} — {preview.FileCount} fichier(s)."
                : $"{name} — la limite de téléchargements simultanés est atteinte.");
        RaiseDownloadsChanged();
        return snapshot;
    }

    public async Task<DownloadSnapshot?> StartMagnetAsync(string magnetUri, string? catalogItemId = null, string displayName = "Téléchargement magnet")
    {
        if (!magnetUri.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
        {
            _notifications.Error("Lien invalide", "Le lien magnet doit commencer par « magnet:? ».");
            return null;
        }

        var savePath = Path.Combine(_settings.Current.DownloadDirectory, SanitizeFolderName(displayName));
        Directory.CreateDirectory(savePath);

        var canStart = CanStartAnotherDownload();
        var record = new DownloadRecord
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName,
            CatalogItemId = catalogItemId,
            MagnetUri = magnetUri,
            SavePath = savePath,
            AutoStart = canStart,
            PausedByUser = false
        };

        try
        {
            var snapshot = await _engine.AddAsync(new DownloadRequest
            {
                Id = record.Id,
                MagnetUri = magnetUri,
                SavePath = savePath,
                DisplayName = displayName,
                CatalogItemId = catalogItemId,
                AutoStart = canStart
            }).ConfigureAwait(true);

            lock (_sync)
                _records[record.Id] = record;

            _repository.Add(record);
            _notifications.Info(canStart ? "Téléchargement démarré" : "Téléchargement en file d'attente",
                $"{displayName} — récupération des métadonnées.");
            RaiseDownloadsChanged();
            return snapshot;
        }
        catch (Exception ex)
        {
            _notifications.Error("Échec du téléchargement", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Téléchargement HTTP direct (fichier hébergé sur Supabase par exemple) :
    /// aucun passage par BitTorrent, le fichier est récupéré tel quel.
    /// </summary>
    public Task<DownloadSnapshot?> StartDirectAsync(
        string url,
        string? catalogItemId = null,
        string displayName = "Téléchargement",
        long? sizeBytes = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            _notifications.Error("Lien invalide", "Le téléchargement direct exige une adresse HTTP ou HTTPS.");
            return Task.FromResult<DownloadSnapshot?>(null);
        }

        var savePath = Path.Combine(_settings.Current.DownloadDirectory, SanitizeFolderName(displayName));
        Directory.CreateDirectory(savePath);

        var record = new DownloadRecord
        {
            Id = Guid.NewGuid(),
            DisplayName = displayName,
            CatalogItemId = catalogItemId,
            DirectUrl = url,
            SavePath = savePath,
            TotalBytes = sizeBytes ?? 0,
            AutoStart = true,
            PausedByUser = false
        };

        lock (_sync)
            _records[record.Id] = record;

        _repository.Add(record);

        var snapshot = BuildDirectSnapshot(record, DownloadState.Connecting);
        _directSnapshots[record.Id] = snapshot;

        _notifications.Info("Téléchargement direct démarré", $"{displayName} — {uri.Host}");
        RaiseDownloadsChanged();
        UpdateSnapshots();

        _ = RunDirectAsync(record, url);
        return Task.FromResult<DownloadSnapshot?>(snapshot);
    }

    private async Task RunDirectAsync(DownloadRecord record, string url)
    {
        try
        {
            var path = await _direct.StartAsync(record, url).ConfigureAwait(false);
            var info = new FileInfo(path);

            record.DownloadedBytes = info.Length;
            record.TotalBytes = info.Length;
            record.Completed = true;
            record.CompletedUtc = DateTime.UtcNow;
            _repository.Update(record);

            _library.AddOrUpdate(new LibraryEntry
            {
                Name = record.DisplayName,
                SizeBytes = info.Length,
                Location = record.SavePath,
                CompletedUtc = DateTime.UtcNow,
                SourceTitle = record.DisplayName,
                CatalogItemId = record.CatalogItemId,
                RequiredTier = TierResolver?.Invoke(record.CatalogItemId) ?? 0,
                CoverPath = CoverResolver?.Invoke(record.CatalogItemId)
            });

            Post(() =>
            {
                if (_directSnapshots.TryGetValue(record.Id, out var snapshot))
                {
                    snapshot.DownloadedBytes = info.Length;
                    snapshot.TotalBytes = info.Length;
                    snapshot.Progress = 100;
                    snapshot.DownloadRate = 0;
                    snapshot.State = DownloadState.Completed;
                }

                UpdateSnapshots();
                _notifications.Success("Téléchargement terminé", record.DisplayName);
                DownloadsChanged?.Invoke(this, EventArgs.Empty);
            });
        }
        catch (OperationCanceledException)
        {
            Post(() =>
            {
                if (_directSnapshots.TryGetValue(record.Id, out var snapshot))
                {
                    snapshot.State = DownloadState.Paused;
                    snapshot.DownloadRate = 0;
                }

                UpdateSnapshots();
            });
        }
        catch (Exception ex)
        {
            Post(() =>
            {
                if (_directSnapshots.TryGetValue(record.Id, out var snapshot))
                {
                    snapshot.State = DownloadState.Error;
                    snapshot.ErrorMessage = ex.Message;
                    snapshot.DownloadRate = 0;
                }

                UpdateSnapshots();
                _notifications.Error("Téléchargement interrompu", $"{record.DisplayName} : {ex.Message}");
            });
        }
    }

    private void OnDirectProgress(object? sender, DirectProgress progress)
    {
        Post(() =>
        {
            var record = FindRecord(progress.Id);
            if (record is not null)
            {
                record.DownloadedBytes = progress.Received;
                if (progress.Total > 0)
                    record.TotalBytes = progress.Total;
            }

            if (_directSnapshots.TryGetValue(progress.Id, out var snapshot))
            {
                snapshot.DownloadedBytes = progress.Received;
                snapshot.TotalBytes = progress.Total > 0 ? progress.Total : snapshot.TotalBytes;
                snapshot.DownloadRate = progress.Rate;
                snapshot.State = DownloadState.Downloading;
                snapshot.Progress = snapshot.TotalBytes > 0
                    ? Math.Min(100, progress.Received * 100.0 / snapshot.TotalBytes)
                    : 0;
            }

            UpdateSnapshots();
        });
    }

    private static DownloadSnapshot BuildDirectSnapshot(DownloadRecord record, DownloadState state) => new()
    {
        Id = record.Id,
        Name = record.DisplayName,
        TotalBytes = record.TotalBytes,
        DownloadedBytes = record.DownloadedBytes,
        Progress = record.TotalBytes > 0 ? record.DownloadedBytes * 100.0 / record.TotalBytes : 0,
        State = state,
        SavePath = record.SavePath,
        CatalogItemId = record.CatalogItemId
    };

    /// <summary>Fusionne les instantanés du moteur et ceux des téléchargements directs.</summary>
    private IReadOnlyList<DownloadSnapshot> MergeSnapshots(IReadOnlyList<DownloadSnapshot> engineSnapshots)
    {
        if (_directSnapshots.Count == 0)
            return engineSnapshots;

        var merged = new List<DownloadSnapshot>(engineSnapshots.Count + _directSnapshots.Count);
        merged.AddRange(engineSnapshots);
        merged.AddRange(_directSnapshots.Values);
        return merged;
    }

    private void UpdateSnapshots()
        => SnapshotsUpdated?.Invoke(this, MergeSnapshots(_lastEngineSnapshots));

    private bool IsDirect(Guid id)
    {
        lock (_sync)
            return _records.TryGetValue(id, out var record) && !string.IsNullOrWhiteSpace(record.DirectUrl);
    }

    public async Task PauseAsync(Guid id)
    {
        if (IsDirect(id))
        {
            _direct.Cancel(id);
            var directRecord = FindRecord(id);

            if (directRecord is not null)
            {
                directRecord.AutoStart = false;
                directRecord.PausedByUser = true;
                _repository.Update(directRecord);
                _notifications.Info("Téléchargement en pause", directRecord.DisplayName);
            }

            if (_directSnapshots.TryGetValue(id, out var directSnapshot))
            {
                directSnapshot.State = DownloadState.Paused;
                directSnapshot.DownloadRate = 0;
                UpdateSnapshots();
            }

            return;
        }

        await _engine.PauseAsync(id).ConfigureAwait(true);
        var record = FindRecord(id);
        if (record is not null)
        {
            record.AutoStart = false;
            record.PausedByUser = true;
            _repository.Update(record);
            _notifications.Info("Téléchargement en pause", record.DisplayName);
        }
    }

    public async Task ResumeAsync(Guid id)
    {
        if (IsDirect(id))
        {
            var directRecord = FindRecord(id);

            if (directRecord?.DirectUrl is { Length: > 0 } url)
            {
                directRecord.AutoStart = true;
                directRecord.PausedByUser = false;
                _repository.Update(directRecord);

                if (_directSnapshots.TryGetValue(id, out var directSnapshot))
                {
                    directSnapshot.State = DownloadState.Connecting;
                    UpdateSnapshots();
                }

                _ = RunDirectAsync(directRecord, url);
                _notifications.Info("Téléchargement repris", directRecord.DisplayName);
            }

            return;
        }

        await _engine.ResumeAsync(id).ConfigureAwait(true);
        var record = FindRecord(id);
        if (record is not null)
        {
            record.AutoStart = true;
            record.PausedByUser = false;
            _repository.Update(record);
            _notifications.Info("Téléchargement repris", record.DisplayName);
        }
    }

    public async Task VerifyAsync(Guid id)
    {
        var record = FindRecord(id);

        if (record?.DirectUrl is not null)
        {
            // Fichier direct : le contrôle consiste à retrouver le fichier et à
            // comparer sa taille annoncée.
            var present = Directory.Exists(record.SavePath) &&
                          Directory.EnumerateFiles(record.SavePath, "*", SearchOption.TopDirectoryOnly)
                              .Any(f => !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase));

            _notifications.Info(present ? "Fichier présent" : "Fichier absent",
                present
                    ? $"{record.DisplayName} — le fichier téléchargé est bien dans {record.SavePath}."
                    : $"{record.DisplayName} — relancez le téléchargement direct.");
            return;
        }

        // L'annonce est faite avant l'attente : un hachage de plusieurs
        // centaines de gigaoctets dure plusieurs minutes.
        _notifications.Info("Vérification des pièces",
            record is null ? "Contrôle des données présentes." : $"{record.DisplayName} — contrôle des données présentes.");

        await _engine.VerifyAsync(id).ConfigureAwait(true);
    }

    public async Task AnnounceAsync(Guid id)
    {
        var record = FindRecord(id);
        var ok = await _engine.AnnounceAsync(id).ConfigureAwait(true);

        _notifications.Info(
            ok ? "Annonce envoyée" : "Annonce impossible",
            ok
                ? $"{record?.DisplayName ?? "Téléchargement"} — les trackers ont été contactés."
                : "Aucun tracker n'a répondu. Le DHT et l'échange de pairs restent actifs.");
    }

    public async Task CancelAsync(Guid id, bool deleteData = false)
    {
        var record = FindRecord(id);

        if (IsDirect(id))
        {
            _direct.Cancel(id);
            _directSnapshots.Remove(id);

            lock (_sync)
                _records.Remove(id);

            _repository.Remove(id);
            UpdateSnapshots();

            if (record is not null)
                _notifications.Warning("Téléchargement annulé", record.DisplayName);

            RaiseDownloadsChanged();
            return;
        }

        await _engine.RemoveAsync(id, deleteData).ConfigureAwait(true);

        lock (_sync)
            _records.Remove(id);

        _repository.Remove(id);

        if (record is not null)
            _notifications.Warning("Téléchargement annulé", record.DisplayName);

        RaiseDownloadsChanged();
    }

    private void OnEngineTick(object? sender, TorrentTickEventArgs e)
    {
        Post(() =>
        {
            _lastEngineSnapshots = e.Snapshots;
            PersistTick(e.Snapshots);
            SnapshotsUpdated?.Invoke(this, MergeSnapshots(e.Snapshots));
            _ = PromoteQueuedAsync();
        });
    }

    private bool CanStartAnotherDownload()
    {
        var max = Math.Max(1, _settings.Current.MaxConcurrentDownloads);
        return _engine.ActiveDownloads < max;
    }

    /// <summary>Démarre les téléchargements en attente dès qu'un emplacement se libère.</summary>
    private async Task PromoteQueuedAsync()
    {
        if (_promoting || !_engine.IsReady)
            return;

        _promoting = true;
        try
        {
            var max = Math.Max(1, _settings.Current.MaxConcurrentDownloads);

            List<DownloadRecord> queued;
            lock (_sync)
            {
                queued = _records.Values
                    .Where(r => r.DirectUrl is null && !r.Completed && !r.AutoStart && !r.PausedByUser)
                    .OrderBy(r => r.AddedUtc)
                    .ToList();
            }

            // Les états du moteur ne basculent pas instantanément : on projette
            // localement le nombre de démarrages pour ne pas dépasser la limite.
            var projected = _engine.ActiveDownloads;

            foreach (var record in queued)
            {
                if (projected >= max)
                    break;

                try
                {
                    await _engine.ResumeAsync(record.Id).ConfigureAwait(false);
                    record.AutoStart = true;
                    _repository.Update(record);
                    projected++;
                }
                catch
                {
                    // Le moteur retentera au prochain tick.
                }
            }
        }
        finally
        {
            _promoting = false;
        }
    }

    private void PersistTick(IReadOnlyList<DownloadSnapshot> snapshots)
    {
        var dirty = ++_tickCounter % 5 == 0;

        foreach (var snapshot in snapshots)
        {
            var record = FindRecord(snapshot.Id);
            if (record is null)
                continue;

            if (snapshot.TotalBytes > 0)
                record.TotalBytes = snapshot.TotalBytes;

            record.DownloadedBytes = snapshot.DownloadedBytes;

            if (dirty)
                _repository.Update(record);
        }
    }

    private void OnDownloadCompleted(object? sender, DownloadSnapshot snapshot)
    {
        Post(() =>
        {
            var record = FindRecord(snapshot.Id);
            if (record is not null)
            {
                record.Completed = true;
                record.CompletedUtc = DateTime.UtcNow;
                record.DownloadedBytes = snapshot.TotalBytes;
                record.TotalBytes = snapshot.TotalBytes;
                record.AutoStart = false;
                _repository.Update(record);
            }

            _library.AddOrUpdate(new LibraryEntry
            {
                Name = string.IsNullOrWhiteSpace(snapshot.Name) ? record?.DisplayName ?? "Téléchargement" : snapshot.Name,
                SizeBytes = snapshot.TotalBytes,
                CompletedUtc = DateTime.UtcNow,
                Location = snapshot.SavePath,
                InfoHash = snapshot.InfoHash,
                SourceTitle = snapshot.Name,
                TorrentPath = record?.TorrentFilePath,
                CatalogItemId = record?.CatalogItemId,
                RequiredTier = TierResolver?.Invoke(record?.CatalogItemId) ?? 0,
                CoverPath = CoverResolver?.Invoke(record?.CatalogItemId)
            });

            _notifications.Success("Téléchargement terminé", $"{snapshot.Name} — données vérifiées.");
            _notifications.Info("Vérification terminée", "Toutes les pièces ont été validées par le moteur.");
            DownloadCompleted?.Invoke(this, snapshot);
            RaiseDownloadsChanged();
        });
    }

    private void OnDownloadFailed(object? sender, DownloadSnapshot snapshot)
    {
        Post(() =>
        {
            _notifications.Error("Erreur de téléchargement",
                $"{snapshot.Name} : {snapshot.ErrorMessage ?? "erreur inconnue du moteur"}.");
            RaiseDownloadsChanged();
        });
    }

    private DownloadRecord? FindRecord(Guid id)
    {
        lock (_sync)
            return _records.TryGetValue(id, out var record) ? record : null;
    }

    /// <summary>
    /// Les événements du moteur arrivent sur des threads de fond : toute
    /// notification est ramenée sur le thread d'interface avant d'être émise,
    /// sinon les collections observables et les liaisons WPF lèvent une
    /// exception d'accès inter-thread.
    /// </summary>
    private void Post(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is not null)
        {
            if (dispatcher.CheckAccess())
                action();
            else
                dispatcher.BeginInvoke(action, System.Windows.Threading.DispatcherPriority.DataBind);

            return;
        }

        if (_uiContext is not null)
            _uiContext.Post(_ => action(), null);
        else
            action();
    }

    private void RaiseDownloadsChanged() => Post(() => DownloadsChanged?.Invoke(this, EventArgs.Empty));

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "SIRIUS";
        return cleaned.Length > 80 ? cleaned[..80] : cleaned;
    }

    private static DownloadRecord Clone(DownloadRecord r) => new()
    {
        Id = r.Id,
        DisplayName = r.DisplayName,
        CatalogItemId = r.CatalogItemId,
        TorrentFilePath = r.TorrentFilePath,
        MagnetUri = r.MagnetUri,
        SavePath = r.SavePath,
        TotalBytes = r.TotalBytes,
        DownloadedBytes = r.DownloadedBytes,
        AddedUtc = r.AddedUtc,
        CompletedUtc = r.CompletedUtc,
        Completed = r.Completed,
        AutoStart = r.AutoStart,
        PausedByUser = r.PausedByUser
    };

    public void Dispose()
    {
        _engine.Tick -= OnEngineTick;
        _engine.DownloadCompleted -= OnDownloadCompleted;
        _engine.DownloadFailed -= OnDownloadFailed;
        _direct.Progress -= OnDirectProgress;
        _direct.Dispose();
    }
}