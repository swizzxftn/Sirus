namespace Sirius.App.Configuration;

public static class AppInfo
{
    public const string Name = "SIRIUS";
    public const string Slogan = "Your downloads. Your universe.";
    /// <summary>
    /// Version réellement compilée. La CI l'injecte (-p:Version=1.0.N) : c'est
    /// elle que compare la mise à jour automatique.
    /// </summary>
    public static string Version { get; } = LireVersion();

    private static string LireVersion()
    {
        var version = typeof(AppInfo).Assembly.GetName().Version;
        return version is null || version.Major <= 0
            ? "1.0.0"
            : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
    }
    public const string BuildLabel = "Release • win-x64";
    public const string Engine = "MonoTorrent 3.0.2 (embarqué)";
    public const string RepositoryNote = "Application de bureau native WPF (.NET 8)";

    public static string VersionLabel => $"Version {Version}";
}
