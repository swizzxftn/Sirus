using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Sirius.App.Services;

public static class ShellService
{
    public static void OpenFolder(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // L'explorateur peut refuser d'ouvrir un chemin réseau momentanément indisponible.
        }
    }

    public static string? PickFolder(string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choisir un dossier",
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            dialog.InitialDirectory = initialDirectory;

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public static string? PickTorrentFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importer un fichier .torrent",
            Filter = "Fichiers BitTorrent (*.torrent)|*.torrent|Tous les fichiers (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            MessageBox.Show(url, "SIRIUS", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public static bool IsAutostartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
        return key?.GetValue("SIRIUS") is string value && !string.IsNullOrWhiteSpace(value);
    }

    public static void SetAutostart(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (key is null)
            return;

        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
                key.SetValue("SIRIUS", $"\"{exe}\" --minimized");
        }
        else
        {
            key.DeleteValue("SIRIUS", false);
        }
    }

    public static void RevealInExplorer(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                OpenFolder(path);
                return;
            }

            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return;
            }

            OpenFolder(System.IO.Path.GetDirectoryName(path) ?? path);
        }
        catch
        {
            // Ignoré volontairement.
        }
    }
}