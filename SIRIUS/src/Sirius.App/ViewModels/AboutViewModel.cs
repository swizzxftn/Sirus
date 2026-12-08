using Sirius.App.Configuration;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Configuration;
using System.Windows.Input;

namespace Sirius.App.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private readonly AppServices _services;

    public AboutViewModel(AppServices services)
    {
        _services = services;

        RechercherMiseAJourCommand = new AsyncRelayCommand(async () =>
        {
            EtatMiseAJour = "Recherche d’une nouvelle version…";
            VerifieEnCours = true;

            try
            {
                EtatMiseAJour = await _services.Update.VerifierMaintenantAsync();
            }
            finally
            {
                VerifieEnCours = false;
                RafraichirMiseAJour();
            }
        });

        RedemarrerPourMiseAJourCommand = new RelayCommand(() =>
        {
            _services.Update.InstallerEtRedemarrer();
            System.Windows.Application.Current?.Shutdown();
        });

        // L'état peut changer tout seul (téléchargement en arrière-plan).
        _services.Update.Changed += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(RafraichirMiseAJour));

        EtatMiseAJour = $"Version {UpdateService.VersionActuelle} installée. La vérification se fait aussi toute seule au démarrage.";
    }

    private void RafraichirMiseAJour()
    {
        var phase = _services.Update.Phase;

        if (phase == UpdatePhase.Prete)
            EtatMiseAJour = $"Version {_services.Update.VersionDisponible} prête : elle s’installera quand vous fermerez SIRIUS.";
        else if (phase == UpdatePhase.Telechargement)
            EtatMiseAJour = $"Version {_services.Update.VersionDisponible} en cours de téléchargement — {(int)(_services.Update.Progression * 100)} %.";

        OnPropertyChanged(nameof(EtatMiseAJour));
        OnPropertyChanged(nameof(MiseAJourDisponible));
        OnPropertyChanged(nameof(BoutonRechercheTexte));
        OnPropertyChanged(nameof(VersionInstallee));
    }

    public ICommand RechercherMiseAJourCommand { get; }
    public ICommand RedemarrerPourMiseAJourCommand { get; }

    private string _etatMiseAJour = string.Empty;
    private bool _verifieEnCours;

    public string EtatMiseAJour
    {
        get => _etatMiseAJour;
        set => SetProperty(ref _etatMiseAJour, value);
    }

    public bool VerifieEnCours
    {
        get => _verifieEnCours;
        set
        {
            if (SetProperty(ref _verifieEnCours, value))
                OnPropertyChanged(nameof(BoutonRechercheTexte));
        }
    }

    /// <summary>Vrai quand une version est téléchargée et attend un redémarrage.</summary>
    public bool MiseAJourDisponible => _services.Update.EstPrete;

    public string VersionInstallee => $"Version installée : {UpdateService.VersionActuelle}";

    public string BoutonRechercheTexte => _verifieEnCours ? "Vérification…" : "Vérifier les mises à jour";

    public string Name => AppInfo.Name;
    public string Version => AppInfo.VersionLabel;
    public string Slogan => AppInfo.Slogan;
    public string Description =>
        "SIRIUS est une application de bureau native Windows (WPF / .NET 8) dédiée au téléchargement BitTorrent. " +
        "Le moteur MonoTorrent est embarqué dans le processus : aucun client externe n'est requis.";

    public string EngineDescription => _services.Engine.EngineDescription;
    public string ListenPortDescription => _services.Engine.GetListenPortDescription();
    public string StorageRoot => AppPaths.Root;
    public string Platform => $"{Environment.OSVersion.VersionString} • {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";
    public string Runtime => $".NET {Environment.Version} • WPF";
    public string Architecture => AppInfo.BuildLabel;

    public string LegalNotices =>
        "SIRIUS ne fournit aucun contenu protégé. Les fiches du catalogue ne contiennent aucun média " +
        "sans média ni torrent associé. Seuls les fichiers .torrent ou liens magnet que vous importez, " +
        "et dont la distribution est autorisée, peuvent être téléchargés.\n\n" +
        "MonoTorrent est distribué sous licence MIT (© Alan McGovern et contributeurs). Les polices Sora et Manrope sont distribuées sous SIL Open Font License 1.1 — les textes de licence d'origine accompagnent les fichiers dans Assets/Fonts. " +
        "Les visuels du catalogue sont des créations locales générées pour SIRIUS. " +
        "Les données utilisateur sont stockées dans %APPDATA%\\SIRIUS et jamais dans le dossier d'installation.\n\n" +
        "Aucune donnée n'est transmise à un serveur tiers en dehors des protocoles BitTorrent " +
        "(trackers, DHT, échange de pairs) nécessaires au téléchargement demandé.";
}