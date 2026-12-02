using Sirius.Core.Models;

namespace Sirius.Core.Configuration;

public sealed class SettingsService
{
    private readonly JsonStore<AppSettings> _store;
    private AppSettings _current;

    public SettingsService() : this(null)
    {
    }

    /// <param name="configPath">Chemin personnalisé (tests). Null = %APPDATA%\SIRIUS\settings.json.</param>
    public SettingsService(string? configPath)
    {
        _store = new JsonStore<AppSettings>(configPath ?? AppPaths.ConfigFile);
        _current = _store.Load();
        _current.Normalize();
        EnsureDefaults(_current);
    }

    public AppSettings Current => _current;

    public event EventHandler? SettingsChanged;

    public void Update(Action<AppSettings> update)
    {
        update(_current);
        _current.Normalize();
        EnsureDefaults(_current);
        _store.Save(_current);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Save()
    {
        _current.Normalize();
        _store.Save(_current);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void EnsureDefaults(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.DownloadDirectory))
            settings.DownloadDirectory = AppPaths.DefaultDownloadDirectory;
    }
}