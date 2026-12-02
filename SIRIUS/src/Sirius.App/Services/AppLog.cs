using System.IO;
using Sirius.Core.Configuration;

namespace Sirius.App.Services;

/// <summary>
/// Journal local de l'application. Chaque anomalie est écrite dans
/// %APPDATA%\SIRIUS\logs afin que l'utilisateur puisse transmettre un rapport
/// exploitable, sans dépendance externe ni télémétrie réseau.
/// </summary>
public static class AppLog
{
    private static readonly object Sync = new();
    private static string? _file;

    public static string LogDirectory => Path.Combine(AppPaths.Root, "logs");

    public static string FilePath
    {
        get
        {
            if (_file is not null)
                return _file;

            try
            {
                Directory.CreateDirectory(LogDirectory);
            }
            catch
            {
                // Si le dossier est inaccessible, on retombe sur le dossier utilisateur.
                try
                {
                    Directory.CreateDirectory(AppPaths.Root);
                }
                catch
                {
                    // Ignoré : l'écriture du journal est best-effort.
                }
            }

            _file = Path.Combine(LogDirectory, $"sirius-{DateTime.Now:yyyyMMdd}.log");
            return _file;
        }
    }

    public static void Write(string scope, string message)
    {
        try
        {
            lock (Sync)
            {
                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{scope}] {message}{Environment.NewLine}";
                File.AppendAllText(FilePath, line);
            }
        }
        catch
        {
            // Le journal ne doit jamais provoquer d'erreur à son tour.
        }
    }

    public static void Error(string scope, Exception exception)
        => Write(scope, $"{exception.GetType().Name} : {exception.Message}{Environment.NewLine}{exception}");
}
