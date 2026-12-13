namespace Sirius.App.Configuration;

public static class AppInfo
{
    public const string Name = "SIRUS";
    public const string Slogan = "Your downloads. Your universe.";
    /// <summary>
    /// Version affichée : « 2.10 ». C'est le numéro de la version publiée, celui
    /// que voit le client dans À propos et dans Mon compte.
    /// </summary>
    public static string Version { get; } = LireVersion(avecBuild: false);

    /// <summary>
    /// Version réellement compilée, « 2.10.N » : la CI ajoute le numéro de
    /// compilation (-p:Version=2.10.N). Sert à comparer deux compilations de la
    /// même version, jamais à s'afficher.
    /// </summary>
    public static string VersionCompilee { get; } = LireVersion(avecBuild: true);

    private static string LireVersion(bool avecBuild)
    {
        var version = typeof(AppInfo).Assembly.GetName().Version;

        if (version is null || version.Major <= 0)
            return avecBuild ? "2.10.0" : "2.10";

        var numero = $"{version.Major}.{version.Minor}";
        return avecBuild ? $"{numero}.{Math.Max(version.Build, 0)}" : numero;
    }
    public const string BuildLabel = "Release • win-x64";
    public const string Engine = "MonoTorrent 3.0.2 (embarqué)";
    public const string RepositoryNote = "Application de bureau native WPF (.NET 8)";

    public static string VersionLabel => $"Version {Version}";
}
