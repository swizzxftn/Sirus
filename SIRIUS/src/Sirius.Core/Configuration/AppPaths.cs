namespace Sirius.Core.Configuration;

/// <summary>
/// Tous les chemins utilisateurs sont sous %APPDATA%\SIRIUS.
/// Aucune donnée utilisateur n'est écrite dans le dossier d'installation.
/// </summary>
public static class AppPaths
{
    public static string Root { get; }
    public static string ConfigFile { get; }
    public static string LibraryFile { get; }
    public static string DownloadsFile { get; }
    public static string CatalogLinksFile { get; }
    public static string RecentFile { get; }
    public static string CacheDirectory { get; }
    public static string TorrentCacheDirectory { get; }
    public static string ImportedTorrentsDirectory { get; }
    public static string CoversDirectory { get; }
    public static string EngineStateFile { get; }

    static AppPaths()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

        Root = Path.Combine(appData, "SIRIUS");
        ConfigFile = Path.Combine(Root, "settings.json");
        LibraryFile = Path.Combine(Root, "library.json");
        DownloadsFile = Path.Combine(Root, "downloads.json");
        CatalogLinksFile = Path.Combine(Root, "catalog-links.json");
        RecentFile = Path.Combine(Root, "recent.json");
        CacheDirectory = Path.Combine(Root, "cache");
        TorrentCacheDirectory = Path.Combine(CacheDirectory, "torrent-engine");
        ImportedTorrentsDirectory = Path.Combine(Root, "torrents");
        CoversDirectory = Path.Combine(Root, "covers");
        EngineStateFile = Path.Combine(Root, "engine-state.benc");
    }

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(TorrentCacheDirectory);
        Directory.CreateDirectory(ImportedTorrentsDirectory);
        Directory.CreateDirectory(CoversDirectory);
    }

    public static string DefaultDownloadDirectory
    {
        get
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(userProfile, "Downloads", "SIRIUS");
        }
    }
}

public sealed class JsonStore<T> where T : new()
{
    private readonly string _path;
    private readonly object _sync = new();

    public JsonStore(string path)
    {
        _path = path;
    }

    public T Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_path))
                    return new T();

                var json = File.ReadAllText(_path);
                return System.Text.Json.JsonSerializer.Deserialize<T>(json, JsonOptions) ?? new T();
            }
            catch
            {
                // Un fichier corrompu ne doit jamais empêcher le démarrage.
                return new T();
            }
        }
    }

    public void Save(T value)
    {
        lock (_sync)
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            try
            {
                var temp = _path + ".tmp";
                File.WriteAllText(temp, System.Text.Json.JsonSerializer.Serialize(value, JsonOptions));
                if (File.Exists(_path))
                    File.Replace(temp, _path, null);
                else
                    File.Move(temp, _path);
            }
            catch (IOException)
            {
                // Disque plein, fichier verrouillé : la persistance est best-effort
                // et ne doit jamais interrompre une action de l'utilisateur.
            }
            catch (UnauthorizedAccessException)
            {
                // Dossier en lecture seule : idem.
            }
        }
    }

    public static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };
}