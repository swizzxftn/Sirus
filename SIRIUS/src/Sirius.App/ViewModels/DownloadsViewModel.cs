using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class DownloadRowViewModel : ObservableObject
{
    private readonly DownloadsViewModel _owner;

    public DownloadRowViewModel(DownloadsViewModel owner, DownloadSnapshot snapshot)
    {
        _owner = owner;

        // Les commandes sont créées une seule fois : les recréer à chaque
        // lecture de propriété multipliait les abonnements au gestionnaire de
        // commandes WPF et provoquait des re-créations inutiles de boutons.
        PauseCommand = new AsyncRelayCommand(() => _owner.PauseAsync(this));
        ResumeCommand = new AsyncRelayCommand(() => _owner.ResumeAsync(this));
        CancelCommand = new AsyncRelayCommand(() => _owner.CancelAsync(this));
        VerifyCommand = new AsyncRelayCommand(() => _owner.VerifyAsync(this));
        AnnounceCommand = new AsyncRelayCommand(() => _owner.AnnounceAsync(this));
        OpenFolderCommand = new RelayCommand(() => _owner.OpenFolder(this));

        Id = snapshot.Id;
        Apply(snapshot);
    }

    public Guid Id { get; }

    private string _name = string.Empty;
    private double _progress;
    private long _totalBytes;
    private long _downloadedBytes;
    private long _downloadRate;
    private long _uploadRate;
    private int _peers;
    private int _seeds;
    private DownloadState _state;
    private string? _error;
    private string? _trackerSummary;
    private bool _stalled;

    public string Name { get => _name; private set => SetProperty(ref _name, value); }
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }
    public DownloadState State { get => _state; private set { if (SetProperty(ref _state, value)) OnPropertyChanged(nameof(StateLabel)); } }
    public string? ErrorMessage { get => _error; private set => SetProperty(ref _error, value); }

    /// <summary>Résumé de l'état des trackers : explique un blocage à 0 pair.</summary>
    public string? TrackerSummary { get => _trackerSummary; private set => SetProperty(ref _trackerSummary, value); }
    public int Peers { get => _peers; private set => SetProperty(ref _peers, value); }
    public int Seeds { get => _seeds; private set => SetProperty(ref _seeds, value); }

    /// <summary>Plus rien ne progresse alors qu'il reste des octets.</summary>
    public bool Stalled { get => _stalled; private set { if (SetProperty(ref _stalled, value)) OnPropertyChanged(nameof(EtaText)); } }

    public long DownloadRate { get => _downloadRate; private set { if (SetProperty(ref _downloadRate, value)) OnPropertyChanged(nameof(SpeedText)); } }
    public long UploadRate { get => _uploadRate; private set { if (SetProperty(ref _uploadRate, value)) OnPropertyChanged(nameof(UploadText)); } }

    public long TotalBytes { get => _totalBytes; private set { if (SetProperty(ref _totalBytes, value)) OnPropertyChanged(nameof(SizeText)); } }
    public long DownloadedBytes { get => _downloadedBytes; private set { if (SetProperty(ref _downloadedBytes, value)) OnPropertyChanged(nameof(SizeText)); } }

    private TimeSpan? _eta;
    public TimeSpan? Eta { get => _eta; private set { if (SetProperty(ref _eta, value)) OnPropertyChanged(nameof(EtaText)); } }

    public string StateLabel => State switch
    {
        DownloadState.Queued => "En file d'attente",
        DownloadState.Connecting => "Connexion",
        DownloadState.Downloading => "Téléchargement",
        DownloadState.Paused => "En pause",
        DownloadState.Verifying => "Vérification des pièces",
        DownloadState.Completed => "Terminé",
        DownloadState.Error => "Erreur",
        _ => "Inconnu"
    };

    public string SpeedText => State == DownloadState.Completed
        ? "Terminé"
        : ByteFormatter.FormatSpeed(DownloadRate);

    public string UploadText => ByteFormatter.FormatSpeed(UploadRate);

    /// <summary>
    /// Le temps restant n'est affiché que s'il veut dire quelque chose. À 99,9 %
    /// et quelques kilo-octets par seconde, il ne ferait que s'allonger.
    /// </summary>
    public string EtaText => State switch
    {
        DownloadState.Completed => "—",
        DownloadState.Paused => "En pause",
        DownloadState.Error => "—",
        DownloadState.Downloading when Stalled => "En attente des derniers blocs",
        DownloadState.Downloading when Progress >= 99.9 => "Finalisation…",
        DownloadState.Downloading when DownloadRate < 16 * 1024 => "Ralenti…",
        _ => ByteFormatter.FormatEta(Eta)
    };

    public string SizeText => $"{ByteFormatter.Format(DownloadedBytes)} / {ByteFormatter.Format(TotalBytes)}";

    public string SourcesText => $"{Peers} pair(s) • {Seeds} source(s)";

    // Sur un torrent de plusieurs centaines de gigaoctets, une décimale reste
    // à 0,0 % pendant longtemps : on affine sous 10 %.
    public string ProgressText => Progress < 10 ? $"{Progress:0.00} %" : $"{Progress:0.0} %";

    public bool IsCompleted => State == DownloadState.Completed;

    /// <summary>Initiale affichée dans la vignette carrée de la maquette.</summary>
    public string Initial => string.IsNullOrWhiteSpace(Name)
        ? "?"
        : Name.Trim()[..1].ToUpperInvariant();
    public bool IsPaused => State == DownloadState.Paused;
    public bool CanPause => State is DownloadState.Downloading or DownloadState.Connecting or DownloadState.Queued;
    public bool CanResume => State is DownloadState.Paused or DownloadState.Error;
    public bool HasError => State == DownloadState.Error && !string.IsNullOrWhiteSpace(ErrorMessage);

    public void Apply(DownloadSnapshot snapshot)
    {
        Name = snapshot.Name;
        Progress = snapshot.Progress;
        TotalBytes = snapshot.TotalBytes;
        DownloadedBytes = snapshot.DownloadedBytes;
        DownloadRate = snapshot.DownloadRate;
        UploadRate = snapshot.UploadRate;
        Peers = snapshot.ConnectedPeers;
        Seeds = snapshot.Seeds;
        Eta = snapshot.Eta;
        Stalled = snapshot.Stalled;
        ErrorMessage = snapshot.ErrorMessage;
        TrackerSummary = snapshot.TrackerSummary;
        State = snapshot.State;

        OnPropertyChanged(nameof(SourcesText));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(EtaText));
        OnPropertyChanged(nameof(SpeedText));
    }

    public ICommand PauseCommand { get; }
    public ICommand ResumeCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand VerifyCommand { get; }
    public ICommand AnnounceCommand { get; }
    public ICommand OpenFolderCommand { get; }
}

public sealed class DownloadsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Dictionary<Guid, DownloadRowViewModel> _rows = new();
    private string _totalSpeedText = "0 o/s";
    private string _totalUploadText = "0 o/s";

    public DownloadsViewModel(AppServices services)
    {
        _services = services;

        ImportTorrentCommand = new AsyncRelayCommand(async () =>
        {
            var path = ShellService.PickTorrentFile();
            if (path is null)
                return;

            try
            {
                var snapshot = await _services.Coordinator.StartTorrentAsync(path);
                if (snapshot is not null)
                    _services.Notifications.Success("Téléchargement ajouté", snapshot.Name);
            }
            catch (Exception ex)
            {
                // Fichier illisible, corrompu ou déjà présent : on informe
                // l'utilisateur au lieu de laisser l'exception remonter.
                _services.Notifications.Error("Fichier .torrent inutilisable", ex.Message);
            }
        });

        ClearCompletedCommand = new AsyncRelayCommand(async () =>
        {
            var completed = Items.Where(i => i.IsCompleted).Select(i => i.Id).ToList();
            if (completed.Count == 0)
            {
                _services.Notifications.Info("Rien à nettoyer", "Aucun téléchargement terminé dans la liste.");
                return;
            }

            foreach (var id in completed)
                await _services.Coordinator.CancelAsync(id, deleteData: false);

            _services.Notifications.Info("Liste nettoyée", "Les téléchargements terminés restent dans la bibliothèque.");
        });

        _services.Coordinator.SnapshotsUpdated += (_, snapshots) => UpdateAll(snapshots);
        _services.Coordinator.DownloadsChanged += (_, _) => SyncFromRecords();
    }

    public ObservableCollection<DownloadRowViewModel> Items { get; } = new();

    /// <summary>Transferts en cours ou en pause (section « Actifs »).</summary>
    public ObservableCollection<DownloadRowViewModel> ActiveItems { get; } = new();

    /// <summary>Transferts terminés (section « Historique »).</summary>
    public ObservableCollection<DownloadRowViewModel> CompletedItems { get; } = new();

    public bool HasActive => ActiveItems.Count > 0;

    public bool HasCompleted => CompletedItems.Count > 0;

    public ICommand ImportTorrentCommand { get; }
    public ICommand ClearCompletedCommand { get; }

    public bool HasItems => Items.Count > 0;
    public bool IsEmpty => Items.Count == 0;
    public string TotalSpeedText { get => _totalSpeedText; private set => SetProperty(ref _totalSpeedText, value); }
    public string TotalUploadText { get => _totalUploadText; private set => SetProperty(ref _totalUploadText, value); }
    public string CountText => $"{Items.Count} téléchargement(s) suivi(s) par le moteur";

    public string ActiveCountText => ActiveItems.Count.ToString();

    public string CompletedCountText => CompletedItems.Count.ToString();

    private void NotifyTotals()
    {
        ActiveItems.Clear();
        CompletedItems.Clear();

        foreach (var row in Items)
        {
            if (row.IsCompleted)
                CompletedItems.Add(row);
            else
                ActiveItems.Add(row);
        }

        OnPropertyChanged(nameof(ActiveCountText));
        OnPropertyChanged(nameof(CompletedCountText));
        OnPropertyChanged(nameof(HasActive));
        OnPropertyChanged(nameof(HasCompleted));
    }

    public bool HasAny => Items.Count > 0;

    public void SyncFromRecords()
    {
        // Ajoute les entrées persistées qui n'ont pas encore d'instantané moteur.
        foreach (var record in _services.Coordinator.Records)
        {
            if (_rows.ContainsKey(record.Id))
                continue;

            var placeholder = new DownloadSnapshot
            {
                Id = record.Id,
                Name = record.DisplayName,
                TotalBytes = record.TotalBytes,
                DownloadedBytes = record.DownloadedBytes,
                Progress = record.TotalBytes > 0 ? record.DownloadedBytes * 100.0 / record.TotalBytes : 0,
                State = record.Completed ? DownloadState.Completed : DownloadState.Queued,
                SavePath = record.SavePath
            };

            var row = new DownloadRowViewModel(this, placeholder);
            _rows[record.Id] = row;
            Items.Add(row);
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
        NotifyTotals();
    }

    private void UpdateAll(IReadOnlyList<DownloadSnapshot> snapshots)
    {
        var seen = new HashSet<Guid>();

        foreach (var snapshot in snapshots)
        {
            seen.Add(snapshot.Id);
            if (_rows.TryGetValue(snapshot.Id, out var row))
            {
                row.Apply(snapshot);
            }
            else
            {
                row = new DownloadRowViewModel(this, snapshot);
                _rows[snapshot.Id] = row;
                Items.Add(row);
            }
        }

        foreach (var stale in _rows.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            if (_rows.Remove(stale, out var row))
                Items.Remove(row);
        }

        TotalSpeedText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.DownloadRate));
        TotalUploadText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.UploadRate));

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
        NotifyTotals();
    }

    public Task PauseAsync(DownloadRowViewModel row) => _services.Coordinator.PauseAsync(row.Id);

    public Task ResumeAsync(DownloadRowViewModel row) => _services.Coordinator.ResumeAsync(row.Id);

    public Task CancelAsync(DownloadRowViewModel row) => _services.Coordinator.CancelAsync(row.Id);

    public Task VerifyAsync(DownloadRowViewModel row) => _services.Coordinator.VerifyAsync(row.Id);

    public Task AnnounceAsync(DownloadRowViewModel row) => _services.Coordinator.AnnounceAsync(row.Id);

    public void OpenFolder(DownloadRowViewModel row)
    {
        var record = _services.Coordinator.Records.FirstOrDefault(r => r.Id == row.Id);
        if (record is null)
        {
            _services.Notifications.Warning("Dossier introuvable", "Ce téléchargement n'est plus suivi.");
            return;
        }

        ShellService.OpenFolder(record.SavePath);
    }
}