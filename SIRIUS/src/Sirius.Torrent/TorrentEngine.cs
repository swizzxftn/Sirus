using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.Trackers;
using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Sirius.Core.Services;

namespace Sirius.Torrenting
{
    /// <summary>
    /// Moteur BitTorrent embarqué (MonoTorrent). Aucun client externe n'est utilisé.
    /// Le moteur gère l'import de .torrent, la vérification des pièces, la
    /// reconstruction des fichiers, la limitation de débit et la reprise.
    /// </summary>
    public sealed class TorrentEngine : ISpeedLimitTarget, IAsyncDisposable
    {
        private readonly object _sync = new();
        private readonly Dictionary<Guid, ManagedTorrent> _items = new();
        private readonly SemaphoreSlim _gate = new(1, 1);

        private ClientEngine? _engine;
        private Timer? _tickTimer;
        private int _downloadLimitBytesPerSecond;
        private int _uploadLimitBytesPerSecond;
        private bool _disposed;

        /// <summary>
        /// Journal du moteur (branché par l'application sur le fichier de log).
        /// Permet d'expliquer a posteriori pourquoi un transfert ne démarre pas.
        /// </summary>
        public static Action<string>? Log { get; set; }

        private static void Trace(string message)
        {
            try
            {
                Log?.Invoke(message);
            }
            catch
            {
                // Le journal ne doit jamais perturber le moteur.
            }
        }

        public bool IsReady { get; private set; }
        public string? InitializationError { get; private set; }
        public string EngineDescription { get; private set; } = "MonoTorrent";

        /// <summary>Émis à chaque seconde avec l'état réel du moteur.</summary>
        public event EventHandler<TorrentTickEventArgs>? Tick;
        public event EventHandler<DownloadSnapshot>? DownloadCompleted;
        public event EventHandler<DownloadSnapshot>? DownloadFailed;

        public async Task InitializeAsync()
        {
            if (IsReady)
                return;

            AppPaths.EnsureCreated();

            try
            {
                var settings = new EngineSettingsBuilder
                {
                    CacheDirectory = AppPaths.TorrentCacheDirectory,
                    MaximumConnections = 500,
                    MaximumHalfOpenConnections = 60,
                    AllowPortForwarding = true,
                    AllowLocalPeerDiscovery = true,
                    AutoSaveLoadDhtCache = true,
                    AutoSaveLoadFastResume = true,
                    AutoSaveLoadMagnetLinkMetadata = true,
                    FastResumeMode = FastResumeMode.BestEffort,
                    DiskCacheBytes = 64 * 1024 * 1024
                }.ToSettings();

                _engine = new ClientEngine(settings);
                var version = typeof(ClientEngine).Assembly.GetName().Version?.ToString(3) ?? "3.x";
                EngineDescription = $"MonoTorrent {version} (moteur embarqué)";
                IsReady = true;
                InitializationError = null;
                Trace($"moteur initialisé ({EngineDescription}), écoute {GetListenPort()}, DHT {GetDhtDescription()}");

                _tickTimer = new Timer(_ => Poll(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
            }
            catch (Exception ex)
            {
                InitializationError = ex.Message;
                EngineDescription = "MonoTorrent (indisponible)";
                IsReady = false;
                Trace($"échec d'initialisation : {ex}");
            }

            await Task.CompletedTask;
        }

        /// <summary>Lit un .torrent sans rien télécharger.</summary>
        public static async Task<TorrentPreview> InspectAsync(string torrentPath)
        {
            if (!File.Exists(torrentPath))
                throw new FileNotFoundException("Fichier .torrent introuvable.", torrentPath);

            var torrent = await Torrent.LoadAsync(torrentPath).ConfigureAwait(false);
            var trackers = torrent.AnnounceUrls
                .SelectMany(tier => tier)
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new TorrentPreview
            {
                Name = torrent.Name ?? Path.GetFileNameWithoutExtension(torrentPath),
                SizeBytes = torrent.Size,
                FileCount = torrent.Files.Count,
                InfoHash = torrent.InfoHashes.V1OrV2.ToHex(),
                TrackerCount = trackers.Count,
                IsPrivate = torrent.IsPrivate,
                SourcePath = torrentPath,
                Trackers = trackers,
                Files = torrent.Files.Select(f => f.Path).Take(50).ToList()
            };
        }

        public async Task<DownloadSnapshot> AddAsync(DownloadRequest request, CancellationToken cancellationToken = default)
        {
            EnsureReady();

            if (!request.HasSource)
                throw new InvalidOperationException("Aucune source BitTorrent valide n'est associée à cet élément.");

            if (!string.IsNullOrWhiteSpace(request.TorrentPath) && !File.Exists(request.TorrentPath))
                throw new FileNotFoundException("Le fichier .torrent associé est introuvable.", request.TorrentPath);

            Directory.CreateDirectory(request.SavePath);

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            TorrentManager manager;
            try
            {
                var settings = BuildTorrentSettings();
                if (!string.IsNullOrWhiteSpace(request.TorrentPath))
                {
                    manager = await _engine!.AddAsync(request.TorrentPath!, request.SavePath, settings).ConfigureAwait(false);
                }
                else
                {
                    var magnet = MagnetLink.Parse(NormalizeMagnet(request.MagnetUri!));
                    manager = await _engine!.AddAsync(magnet, request.SavePath, settings).ConfigureAwait(false);
                }
            }
            finally
            {
                _gate.Release();
            }

            var item = new ManagedTorrent
            {
                Id = request.Id,
                Manager = manager,
                Request = request,
                PausedByUser = request.PausedByUser
            };

            lock (_sync)
                _items[request.Id] = item;

            if (request.AutoStart)
            {
                try
                {
                    await manager.StartAsync().ConfigureAwait(false);
                    Trace($"démarrage « {manager.Name} » vers {request.SavePath}");
                }
                catch (Exception ex)
                {
                    item.ErrorMessage = ex.Message;
                    Trace($"échec du démarrage de « {manager.Name} » : {ex.Message}");
                }
            }
            else
            {
                Trace($"« {manager.Name} » mis en file d'attente (emplacement actif indisponible)");
            }

            return CreateSnapshot(item);
        }

        public async Task PauseAsync(Guid id)
        {
            var item = Find(id);
            if (item is null)
                return;

            item.PausedByUser = true;
            try
            {
                await item.Manager.PauseAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                item.ErrorMessage = ex.Message;
            }

        }

        public async Task ResumeAsync(Guid id)
        {
            var item = Find(id);
            if (item is null)
                return;

            item.PausedByUser = false;
            item.ErrorMessage = null;
            item.ErrorRaised = false;

            try
            {
                await item.Manager.StartAsync().ConfigureAwait(false);
                Trace($"reprise de « {item.Manager.Name} »");
            }
            catch (Exception ex)
            {
                item.ErrorMessage = ex.Message;
                Trace($"échec de la reprise de « {item.Manager.Name} » : {ex.Message}");
            }

        }

        /// <summary>
        /// Relance une vérification complète des pièces déjà présentes sur le disque.
        /// MonoTorrent n'autorise le hachage que lorsque le gestionnaire est
        /// <b>arrêté</b> (état « Stopped ») : une simple pause lève
        /// « A hashcheck can only be performed when the manager is stopped ».
        /// </summary>
        public async Task VerifyAsync(Guid id)
        {
            var item = Find(id);
            if (item is null)
                return;

            try
            {
                item.ErrorMessage = null;
                item.ErrorRaised = false;

                if (item.Manager.State != TorrentState.Stopped)
                    await item.Manager.StopAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false);

                // La reprise est demandée au moteur lui-même : il relance le
                // torrent dès que le hachage est terminé.
                Trace($"vérification des pièces de « {item.Manager.Name} » (état {item.Manager.State})");

                await item.Manager
                    .HashCheckAsync(autoStart: item.Request.AutoStart && !item.PausedByUser)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                item.ErrorMessage = ex.Message;
                Trace($"échec de la vérification de « {item.Manager.Name} » : {ex.Message}");
            }
        }

        /// <summary>Force une annonce vers tous les trackers du torrent.</summary>
        public async Task<bool> AnnounceAsync(Guid id)
        {
            var item = Find(id);
            if (item is null)
                return false;

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await item.Manager.TrackerManager.AnnounceAsync(TorrentEvent.None, timeout.Token);
                Trace($"annonce forcée pour « {item.Manager.Name} » : {ReadTrackers(item.Manager).Summary}");
                return true;
            }
            catch (Exception ex)
            {
                item.ErrorMessage = ex.Message;
                return false;
            }
        }

        public async Task RemoveAsync(Guid id, bool deleteDownloadedData)
        {
            ManagedTorrent? item;
            lock (_sync)
            {
                if (!_items.TryGetValue(id, out item))
                    return;
                _items.Remove(id);
            }

            try
            {
                await item.Manager.StopAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
            }
            catch
            {
                // Le torrent peut déjà être arrêté ou en erreur.
            }

            try
            {
                await _engine!.RemoveAsync(
                    item.Manager,
                    deleteDownloadedData ? RemoveMode.CacheDataAndDownloadedData : RemoveMode.CacheDataOnly).ConfigureAwait(false);
            }
            catch
            {
                // Suppression best-effort : les fichiers restent sur le disque.
            }

        }

        public DownloadSnapshot? GetSnapshot(Guid id)
        {
            ManagedTorrent? item;
            lock (_sync)
                _items.TryGetValue(id, out item);
            return item is null ? null : CreateSnapshot(item);
        }

        public IReadOnlyList<DownloadSnapshot> GetSnapshots()
        {
            List<ManagedTorrent> items;
            lock (_sync)
                items = _items.Values.ToList();
            return items.Select(CreateSnapshot).ToList();
        }

        public long TotalDownloadRate { get; private set; }

        public long TotalUploadRate { get; private set; }

        public int ActiveDownloads
        {
            get
            {
                lock (_sync)
                {
                    return _items.Values.Count(i => !i.PausedByUser && !i.CompletionRaised &&
                        i.Manager.State is TorrentState.Downloading or TorrentState.Metadata or TorrentState.Starting);
                }
            }
        }

        public int TotalDownloads
        {
            get
            {
                lock (_sync)
                    return _items.Count;
            }
        }

        public TorrentEngineState GetEngineState() => new()
        {
            IsReady = IsReady,
            EngineDescription = EngineDescription,
            DownloadRate = TotalDownloadRate,
            UploadRate = TotalUploadRate,
            ActiveDownloads = ActiveDownloads,
            TotalDownloads = TotalDownloads,
            ListenPort = GetListenPort(),
            DhtEnabled = _engine is not null
        };

        public string GetListenPortDescription()
        {
            var port = GetListenPort();
            return port > 0 ? $"Écoute TCP/UDP : {port}" : "Écoute TCP/UDP : port attribué dynamiquement";
        }

        /// <summary>
        /// Applique les limites à chaud, au niveau du moteur, donc à l'ensemble
        /// des téléchargements actifs (MonoTorrent 3.0.2 : ClientEngine.UpdateSettingsAsync).
        /// </summary>
        public async Task ApplyRateLimitsAsync(int downloadBytesPerSecond, int uploadBytesPerSecond)
        {
            _downloadLimitBytesPerSecond = Math.Max(0, downloadBytesPerSecond);
            _uploadLimitBytesPerSecond = Math.Max(0, uploadBytesPerSecond);

            if (_engine is null)
                return;

            try
            {
                var current = _engine.Settings;
                if (current.MaximumDownloadRate == _downloadLimitBytesPerSecond &&
                    current.MaximumUploadRate == _uploadLimitBytesPerSecond)
                    return;

                var updated = new EngineSettingsBuilder(current)
                {
                    MaximumDownloadRate = _downloadLimitBytesPerSecond,
                    MaximumUploadRate = _uploadLimitBytesPerSecond,
                    MaximumConnections = Math.Max(current.MaximumConnections, 500),
                    MaximumHalfOpenConnections = Math.Max(current.MaximumHalfOpenConnections, 60)
                }.ToSettings();

                await _engine.UpdateSettingsAsync(updated).ConfigureAwait(false);
            }
            catch
            {
                // Une limite non appliquée ne doit jamais interrompre les transferts.
            }
        }

        private static TorrentSettings BuildTorrentSettings()
        {
            // Les limites de débit sont appliquées globalement par le moteur.
            return new TorrentSettingsBuilder
            {
                // Un torrent à beaucoup de sources (209 Go ici) profite d'un
                // grand nombre de connexions : chaque pair supplémentaire peut
                // fournir un morceau en parallèle.
                MaximumConnections = 250,
                MaximumDownloadRate = 0,
                MaximumUploadRate = 0,
                CreateContainingDirectory = true,
                AllowDht = true,
                AllowPeerExchange = true,
                // Plus de slots d'envoi = les pairs nous « unchoke » plus
                // volontiers en retour (réciprocité BitTorrent).
                UploadSlots = 16
            }.ToSettings();
        }

        public string GetDhtDescription()
        {
            try
            {
                var dht = _engine?.Dht;
                if (dht is null)
                    return "DHT : indisponible";

                return $"DHT : {TranslateDhtState(dht.State.ToString())} — {dht.NodeCount} nœud(s)";
            }
            catch
            {
                return "DHT : indisponible";
            }
        }

        private static string TranslateDhtState(string state) => state switch
        {
            "Initialising" => "initialisation",
            "Bootstrap" => "amorçage",
            "Ready" => "actif",
            "Inactive" => "inactif",
            _ => state
        };

        private int GetListenPort()
        {
            try
            {
                var endpoint = _engine?.Settings.ListenEndPoints.Values.FirstOrDefault();
                return endpoint?.Port ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        private ManagedTorrent? Find(Guid id)
        {
            lock (_sync)
                return _items.TryGetValue(id, out var item) ? item : null;
        }

        private void Poll()
        {
            if (_disposed || _engine is null)
                return;

            try
            {
                TotalDownloadRate = _engine.TotalDownloadRate;
                TotalUploadRate = _engine.TotalUploadRate;

                List<ManagedTorrent> items;
                lock (_sync)
                    items = _items.Values.ToList();

                var snapshots = new List<DownloadSnapshot>(items.Count);
                foreach (var item in items)
                {
                    var snapshot = CreateSnapshot(item);
                    snapshots.Add(snapshot);

                    if (snapshot.State == DownloadState.Completed && !item.CompletionRaised)
                    {
                        item.CompletionRaised = true;
                        DownloadCompleted?.Invoke(this, snapshot);
                    }
                    else if (snapshot.State == DownloadState.Error && !item.ErrorRaised)
                    {
                        item.ErrorRaised = true;
                        DownloadFailed?.Invoke(this, snapshot);
                    }
                }

                Tick?.Invoke(this, new TorrentTickEventArgs
                {
                    Snapshots = snapshots,
                    DownloadRate = TotalDownloadRate,
                    UploadRate = TotalUploadRate
                });
            }
            catch
            {
                // Un tick ne doit jamais faire tomber le moteur.
            }
        }

        private DownloadSnapshot CreateSnapshot(ManagedTorrent item)
        {
            var manager = item.Manager;
            long total = 0;
            double progress = 0;

            try
            {
                total = manager.Torrent?.Size ?? 0;
                progress = manager.Progress;
            }
            catch
            {
                // Le torrent peut être en cours d'initialisation.
            }

            // Auto-guérison : dès que le gestionnaire est réellement actif, les
            // messages d'erreur précédents sont effacés (sinon une ancienne
            // erreur figeait la ligne en « Erreur » pour toute la session).
            if (manager.Error is null && manager.State is TorrentState.Downloading
                or TorrentState.Seeding or TorrentState.Metadata or TorrentState.Hashing)
            {
                item.ErrorMessage = null;
            }

            var downloaded = total > 0 ? (long)Math.Round(total * Math.Clamp(progress, 0, 100) / 100.0) : 0;
            var rate = SafeRate(manager);
            var state = MapState(item, progress);
            var trackers = ReadTrackers(manager);

            // Blocage : plus aucun octet reçu depuis une minute alors qu'il en
            // reste. C'est exactement le 99,9 % qui n'avance plus.
            var maintenant = DateTime.UtcNow;
            if (Math.Abs(progress - item.DerniereProgression) > 0.0001)
            {
                item.DerniereProgression = progress;
                item.DernierMouvementUtc = maintenant;
            }

            var complet = state == DownloadState.Completed;
            item.Stalled = !complet
                && state == DownloadState.Downloading
                && (maintenant - item.DernierMouvementUtc).TotalSeconds >= 45;

            // Une annonce de secours quand la fin traîne : elle ramène parfois
            // le pair qui détient les derniers blocs.
            if (item.Stalled && (maintenant - item.DerniereAnnonceUtc).TotalSeconds >= 60)
            {
                item.DerniereAnnonceUtc = maintenant;
                RelancerAnnonce(item);
            }

            // Sous quelques kilo-octets par seconde, un temps restant n'a plus
            // aucun sens : il ne ferait que doubler à chaque seconde.
            TimeSpan? eta = null;
            if (state == DownloadState.Downloading && rate >= 16 * 1024 && total > downloaded)
            {
                var secondes = (total - downloaded) / (double)rate;
                if (secondes <= TimeSpan.FromDays(7).TotalSeconds)
                    eta = TimeSpan.FromSeconds(secondes);
            }
            else if (complet)
            {
                eta = TimeSpan.Zero;
            }

            var error = item.ErrorMessage ?? manager.Error?.Exception.Message;

            return new DownloadSnapshot
            {
                Id = item.Id,
                Name = string.IsNullOrWhiteSpace(manager.Name) ? item.Request.DisplayName : manager.Name,
                TotalBytes = total,
                DownloadedBytes = downloaded,
                Progress = Math.Clamp(progress, 0, 100),
                DownloadRate = rate,
                UploadRate = SafeUploadRate(manager),
                ConnectedPeers = SafeConnections(manager),
                KnownPeers = SafeKnownPeers(manager),
                Seeds = SafeSeeds(manager),
                Eta = eta,
                Stalled = item.Stalled,
                State = state,
                ErrorMessage = error,
                SavePath = manager.SavePath,
                CatalogItemId = item.Request.CatalogItemId,
                InfoHash = SafeInfoHash(manager),
                TrackerTotal = trackers.Total,
                TrackerOk = trackers.Ok,
                TrackerSummary = trackers.Summary
            };
        }

        private static DownloadState MapState(ManagedTorrent item, double progress)
        {
            var manager = item.Manager;

            if (manager.Error is not null || !string.IsNullOrEmpty(item.ErrorMessage))
                return DownloadState.Error;

            if (item.PausedByUser || manager.State == TorrentState.Paused)
                return DownloadState.Paused;

            switch (manager.State)
            {
                case TorrentState.Hashing:
                case TorrentState.HashingPaused:
                case TorrentState.FetchingHashes:
                    return DownloadState.Verifying;
                case TorrentState.Seeding:
                    return DownloadState.Completed;
                case TorrentState.Downloading:
                    // 100 % pile est rare : MonoTorrent expose l'état réel de
                    // complétion, on s'en sert pour sortir du 99,9 % figé.
                    return (progress >= 100 || SafeComplete(manager))
                        ? DownloadState.Completed
                        : DownloadState.Downloading;
                case TorrentState.Metadata:
                case TorrentState.Starting:
                case TorrentState.Stopping:
                    return DownloadState.Connecting;
                case TorrentState.Stopped:
                    return DownloadState.Queued;
                default:
                    return DownloadState.Queued;
            }
        }

        /// <summary>
        /// Résume l'état réel des trackers : nombre total, nombre répondant et
        /// premier message d'échec. C'est l'information qui explique un
        /// téléchargement bloqué à 0 pair.
        /// </summary>
        private static (int Total, int Ok, string? Summary) ReadTrackers(TorrentManager manager)
        {
            try
            {
                var trackers = manager.TrackerManager?.Tiers?.SelectMany(t => t.Trackers).ToList();
                if (trackers is null || trackers.Count == 0)
                    return (0, 0, "Aucun tracker : découverte par DHT et échange de pairs uniquement.");

                var ok = trackers.Count(t => t.Status == TrackerState.Ok);
                var failing = trackers.FirstOrDefault(t => t.Status is TrackerState.Offline or TrackerState.InvalidResponse);
                var summary = failing is null
                    ? $"{trackers.Count} tracker(s) — {ok} répondent."
                    : $"{trackers.Count} tracker(s) — {ok} répondent, échec : {ExplainTracker(failing)}";

                return (trackers.Count, ok, summary);
            }
            catch
            {
                return (0, 0, null);
            }
        }

        private static string ExplainTracker(ITracker tracker)
        {
            var message = !string.IsNullOrWhiteSpace(tracker.FailureMessage)
                ? tracker.FailureMessage
                : !string.IsNullOrWhiteSpace(tracker.WarningMessage)
                    ? tracker.WarningMessage
                    : tracker.Status.ToString();

            if (message.Length > 90)
                message = message[..90] + "…";

            return $"{tracker.Uri?.Host ?? "tracker"} ({message})";
        }

        private static bool SafeComplete(TorrentManager manager)
        {
            try { return manager.Complete; }
            catch { return false; }
        }

        /// <summary>Annonce de secours, sans jamais bloquer le cycle d'affichage.</summary>
        private void RelancerAnnonce(ManagedTorrent item)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    await item.Manager.TrackerManager.AnnounceAsync(TorrentEvent.None, timeout.Token).ConfigureAwait(false);
                    Trace($"fin de téléchargement lente : annonce relancée pour « {item.Manager.Name} »");
                }
                catch (Exception ex)
                {
                    Trace($"annonce de secours impossible : {ex.Message}");
                }
            });
        }

        private static long SafeRate(TorrentManager manager)
        {
            try { return manager.Monitor.DownloadRate; }
            catch { return 0; }
        }

        private static long SafeUploadRate(TorrentManager manager)
        {
            try { return manager.Monitor.UploadRate; }
            catch { return 0; }
        }

        private static int SafeConnections(TorrentManager manager)
        {
            try { return manager.OpenConnections; }
            catch { return 0; }
        }

        private static int SafeKnownPeers(TorrentManager manager)
        {
            try { return manager.Peers.Available + manager.Peers.Seeds; }
            catch { return 0; }
        }

        private static string? SafeInfoHash(TorrentManager manager)
        {
            try { return manager.InfoHashes.V1OrV2.ToHex(); }
            catch { return null; }
        }

        private static int SafeSeeds(TorrentManager manager)
        {
            try { return manager.Peers.Seeds; }
            catch { return 0; }
        }

        private static string NormalizeMagnet(string magnet)
        {
            magnet = magnet.Trim();
            if (!magnet.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Le lien magnet doit commencer par « magnet:? ».");
            return magnet;
        }

        private void EnsureReady()
        {
            if (!IsReady || _engine is null)
                throw new InvalidOperationException(
                    InitializationError is null
                        ? "Le moteur BitTorrent n'est pas initialisé."
                        : $"Le moteur BitTorrent n'a pas pu démarrer : {InitializationError}");
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
                return;

            _disposed = true;
            _tickTimer?.Dispose();

            if (_engine is not null)
            {
                try
                {
                    await _engine.StopAllAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                }
                catch
                {
                    // Arrêt best-effort.
                }

                try { _engine.Dispose(); }
                catch { /* ignore */ }
            }

            _gate.Dispose();
        }

        private sealed class ManagedTorrent
        {
            public required Guid Id { get; init; }
            public required TorrentManager Manager { get; init; }
            public required DownloadRequest Request { get; init; }
            public bool PausedByUser { get; set; }
            public bool CompletionRaised { get; set; }
            public bool ErrorRaised { get; set; }
            public string? ErrorMessage { get; set; }

            // Suivi du blocage : une progression figée pendant une minute alors
            // qu'il reste des octets signale une fin de téléchargement sans
            // source. On relance alors une annonce, au lieu de laisser l'ETA
            // grimper indéfiniment.
            public double DerniereProgression { get; set; } = -1;
            public DateTime DernierMouvementUtc { get; set; } = DateTime.UtcNow;
            public DateTime DerniereAnnonceUtc { get; set; } = DateTime.MinValue;
            public bool Stalled { get; set; }
        }
    }

    public sealed class TorrentTickEventArgs : EventArgs
    {
        public IReadOnlyList<DownloadSnapshot> Snapshots { get; init; } = Array.Empty<DownloadSnapshot>();
        public long DownloadRate { get; init; }
        public long UploadRate { get; init; }
    }
}