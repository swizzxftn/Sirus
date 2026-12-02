using Sirius.App.Configuration;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Configuration;

namespace Sirius.App.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private readonly AppServices _services;

    public AboutViewModel(AppServices services)
    {
        _services = services;
    }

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
        "SIRIUS ne fournit aucun contenu protégé. Les éléments du catalogue sont des démonstrations visuelles " +
        "sans média ni torrent associé. Seuls les fichiers .torrent ou liens magnet que vous importez, " +
        "et dont la distribution est autorisée, peuvent être téléchargés.\n\n" +
        "MonoTorrent est distribué sous licence MIT (© Alan McGovern et contributeurs). Les polices Sirius Display (instance statique dérivée d'Archivo, chasse étendue, graisse 900) et Rajdhani sont distribuées sous SIL Open Font License 1.1 — les textes de licence d'origine accompagnent les fichiers dans Assets/Fonts. " +
        "Les visuels du catalogue sont des créations locales générées pour SIRIUS. " +
        "Les données utilisateur sont stockées dans %APPDATA%\\SIRIUS et jamais dans le dossier d'installation.\n\n" +
        "Aucune donnée n'est transmise à un serveur tiers en dehors des protocoles BitTorrent " +
        "(trackers, DHT, échange de pairs) nécessaires au téléchargement demandé.";
}