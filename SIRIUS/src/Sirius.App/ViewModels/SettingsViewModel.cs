using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Configuration;

namespace Sirius.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private string _cacheSizeText = "—";

    public SettingsViewModel(AppServices services)
    {
        _services = services;

        ChooseFolderCommand = new RelayCommand(() =>
        {
            var selected = ShellService.PickFolder(DownloadDirectory);
            if (selected is not null)
            {
                DownloadDirectory = selected;
                _services.Notifications.Success("Dossier mis à jour", selected);
            }
        });

        OpenFolderCommand = new RelayCommand(() => ShellService.OpenFolder(DownloadDirectory));

        ClearCacheCommand = new RelayCommand(() =>
        {
            try
            {
                _services.Storage.ClearCache();
                _services.Notifications.Success("Cache nettoyé", "Les caches du moteur et les métadonnées temporaires ont été supprimés.");
            }
            catch (Exception ex)
            {
                // Un fichier verrouillé par le moteur ne doit pas faire tomber l'application.
                _services.Notifications.Warning("Cache partiellement nettoyé", ex.Message);
            }

            RefreshStorage();
        });

        RefreshStorage();
    }

    public ICommand ChooseFolderCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ClearCacheCommand { get; }

    public string DownloadDirectory
    {
        get => _services.Settings.Current.DownloadDirectory;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == DownloadDirectory)
                return;

            _services.Settings.Update(s => s.DownloadDirectory = value);
            OnPropertyChanged();
            _services.Notifications.Info("Dossier de téléchargement", value);
        }
    }

    public int MaxConcurrentDownloads
    {
        get => _services.Settings.Current.MaxConcurrentDownloads;
        set
        {
            if (value == MaxConcurrentDownloads)
                return;
            _services.Settings.Update(s => s.MaxConcurrentDownloads = Math.Clamp(value, 1, 10));
            OnPropertyChanged();
        }
    }

    public int DownloadLimitKbps
    {
        get => _services.Settings.Current.DownloadLimitKbps;
        set
        {
            var clamped = Math.Max(0, value);
            if (clamped == DownloadLimitKbps)
                return;
            _services.Settings.Update(s => s.DownloadLimitKbps = clamped);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DownloadLimitHelp));
        }
    }

    public int UploadLimitKbps
    {
        get => _services.Settings.Current.UploadLimitKbps;
        set
        {
            var clamped = Math.Max(0, value);
            if (clamped == UploadLimitKbps)
                return;
            _services.Settings.Update(s => s.UploadLimitKbps = clamped);
            OnPropertyChanged();
        }
    }

    public int FreeBandwidthPercent
    {
        get => _services.Settings.Current.FreeBandwidthPercent;
        set
        {
            var clamped = Math.Clamp(value, 10, 100);
            if (clamped == FreeBandwidthPercent)
                return;
            _services.Settings.Update(s => s.FreeBandwidthPercent = clamped);
            OnPropertyChanged();
            OnPropertyChanged(nameof(FreeAllowanceHelp));
        }
    }

    public bool StartWithWindows
    {
        get => _services.Settings.Current.StartWithWindows;
        set
        {
            if (value == StartWithWindows)
                return;
            _services.Settings.Update(s => s.StartWithWindows = value);
            try
            {
                ShellService.SetAutostart(value);
            }
            catch (Exception ex)
            {
                _services.Notifications.Warning("Démarrage automatique", ex.Message);
            }
            OnPropertyChanged();
        }
    }

    public bool AnimationsEnabled
    {
        get => _services.Settings.Current.AnimationsEnabled;
        set
        {
            if (value == AnimationsEnabled)
                return;
            _services.Settings.Update(s => s.AnimationsEnabled = value);
            OnPropertyChanged();
        }
    }

    public bool ReducedAnimations
    {
        get => _services.Settings.Current.ReducedAnimations;
        set
        {
            if (value == ReducedAnimations)
                return;
            _services.Settings.Update(s => s.ReducedAnimations = value);
            OnPropertyChanged();
        }
    }

    public string DownloadLimitHelp => _services.SpeedLimit.DescribeDownloadLimit();

    public string FreeAllowanceHelp =>
        $"Sirius Free utilise {FreeBandwidthPercent} % de {ByteFormatter.FormatSpeed(_services.SpeedLimit.ReferenceBytesPerSecond)} de référence.";

    public string CacheSizeText { get => _cacheSizeText; private set => SetProperty(ref _cacheSizeText, value); }

    public string StorageRoot => AppPaths.Root;

    public string EngineDescription => _services.Engine.EngineDescription;

    public string ListenPortDescription => _services.Engine.GetListenPortDescription();

    public string DhtDescription => _services.Engine.GetDhtDescription();

    public void RefreshStorage()
    {
        CacheSizeText = ByteFormatter.Format(_services.Storage.GetCacheSizeBytes());
        OnPropertyChanged(nameof(StorageRoot));
        OnPropertyChanged(nameof(EngineDescription));
        OnPropertyChanged(nameof(ListenPortDescription));
        OnPropertyChanged(nameof(DhtDescription));
        OnPropertyChanged(nameof(DownloadLimitHelp));
        OnPropertyChanged(nameof(FreeAllowanceHelp));
    }
}