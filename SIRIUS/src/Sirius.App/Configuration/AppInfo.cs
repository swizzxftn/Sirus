namespace Sirius.App.Configuration;

public static class AppInfo
{
    public const string Name = "SIRIUS";
    public const string Slogan = "Your downloads. Your universe.";
    public const string Version = "1.0.0";
    public const string BuildLabel = "Release • win-x64";
    public const string Engine = "MonoTorrent 3.0.2 (embarqué)";
    public const string RepositoryNote = "Application de bureau native WPF (.NET 8)";

    public static string VersionLabel => $"Version {Version}";
}
