using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using Sirius.Core.Models;

namespace Sirius.Admin;

public partial class MainWindow : Window
{
    private readonly string _statePath;
    private bool _building;

    public MainWindow()
    {
        InitializeComponent();

        _statePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SIRIUS", "admin-state.json");

        LoadState();

        ItemsList.ItemsSource = Items;
        if (Items.Count > 0)
            ItemsList.SelectedIndex = 0;

        AppendLog("SIRIUS Admin prêt.");
        AppendLog("1) Choisissez une fiche, 2) renseignez le .torrent et le visuel, 3) compilez.");
    }

    public ObservableCollection<AdminItem> Items { get; } = new();

    // ------------------------------------------------------------------
    // Fiches
    // ------------------------------------------------------------------

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var item = new AdminItem { Title = $"Fiche {Items.Count + 1}" };
        Items.Add(item);
        ItemsList.SelectedItem = item;
    }

    /// <summary>
    /// Supprime la fiche : d'abord dans l'atelier, puis sur le catalogue en
    /// ligne, pour que le client ne l'affiche plus.
    /// </summary>
    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not AdminItem item)
            return;

        var confirmation = MessageBox.Show(
            $"Supprimer « {item.Title} » ?\n\n" +
            "La fiche sera retirée du catalogue en ligne : le client ne l'affichera plus.\n" +
            "Les fichiers déjà téléchargés sur les postes clients ne sont pas touchés.",
            "SIRIUS Admin", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (confirmation != MessageBoxResult.Yes)
            return;

        var url = CloudUrlBox.Text;
        var cle = CloudKeyBox.Password;
        var enLigne = !string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(cle);

        Items.Remove(item);
        SaveState();

        if (!enLigne)
        {
            AppendLog($"« {item.Title} » retiré de l'atelier. Aucun projet Supabase configuré : rien à supprimer en ligne.");
            return;
        }

        PublishButton.IsEnabled = false;
        BuildButton.IsEnabled = false;

        try
        {
            AppendLog($"=== Suppression de « {item.Title} » ===");
            await SupabasePublisher.DeleteAsync(url, cle, item, new Progress<string>(AppendLog));
            AppendLog("Suppression terminée : le client ne verra plus cette fiche.");
        }
        catch (Exception ex)
        {
            AppendLog("ERREUR : " + ex.Message);
            MessageBox.Show(
                ex.Message + "\n\nLa fiche a bien été retirée de l'atelier, mais reste en ligne.",
                "SIRIUS Admin", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            PublishButton.IsEnabled = true;
            BuildButton.IsEnabled = true;
        }
    }

    private void BrowseTorrent_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not AdminItem item)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Choisir un fichier .torrent",
            Filter = "Fichiers BitTorrent (*.torrent)|*.torrent|Tous les fichiers (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
            item.TorrentPath = dialog.FileName;
    }

    /// <summary>Affiche en clair le droit réellement porté par la clé saisie.</summary>
    private void CloudKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
        => RefreshCloudRole();

    private void RevealCloudKey_Changed(object sender, RoutedEventArgs e)
    {
        // PasswordChar = 0 affiche la clé réelle ; par défaut elle reste masquée.
        CloudKeyBox.PasswordChar = RevealCloudKey.IsChecked == true ? '\0' : '●';
    }

    private void RefreshCloudRole()
    {
        if (CloudRoleText is null)
            return;

        var role = SupabasePublisher.InspectRole(CloudKeyBox.Password);

        CloudRoleText.Text = role switch
        {
            "service_role" => "Rôle détecté : service_role — écriture autorisée.",
            "anon" => "Rôle détecté : anon (clé publique) — écriture refusée par les règles RLS. Collez la clé service_role.",
            null => "Rôle détecté : clé absente ou illisible.",
            _ => $"Rôle détecté : {role}."
        };
    }

    /// <summary>Le sélecteur suit la fiche sélectionnée.</summary>
    private void ItemsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ItemsList.SelectedItem is AdminItem item && NiveauBox is not null)
            NiveauBox.SelectedIndex = Math.Clamp(item.Niveau, 1, 3) - 1;
    }

    /// <summary>Le niveau choisi est écrit dans la fiche, puis publié avec elle.</summary>
    private void Niveau_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ItemsList?.SelectedItem is AdminItem item &&
            NiveauBox?.SelectedItem is System.Windows.Controls.ComboBoxItem selected &&
            selected.Tag is string tag &&
            int.TryParse(tag, out var niveau))
        {
            item.Niveau = niveau;
        }
    }

    private void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not AdminItem item)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Fichier à distribuer (téléchargement direct)",
            Filter = "Tous les fichiers (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
            item.FilePath = dialog.FileName;
    }

    private void BrowseCover_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not AdminItem item)
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Choisir un visuel",
            Filter = "Images (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png|Tous les fichiers (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
            item.CoverPath = dialog.FileName;
    }

    private void BrowseProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Dossier du projet SIRIUS" };
        if (dialog.ShowDialog() == true)
        {
            ProjectBox.Text = dialog.FolderName;
            UpdateOutputDefault();
        }
    }

    private void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Enregistrer le client compilé",
            Filter = "Exécutable (*.exe)|*.exe",
            FileName = "Sirius-Personnalise.exe",
            InitialDirectory = SolutionRoot() ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dialog.ShowDialog() == true)
            OutputBox.Text = dialog.FileName;
    }

    // ------------------------------------------------------------------
    // Compilation
    // ------------------------------------------------------------------

    private async void Build_Click(object sender, RoutedEventArgs e)
    {
        if (_building)
            return;

        var items = Items.Where(i => i.IsValid).ToList();
        if (items.Count == 0)
        {
            MessageBox.Show("Ajoutez au moins une fiche avec un titre.", "SIRIUS Admin",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var sdk = ClientBuilder.DotnetVersion();
        if (sdk is null)
        {
            var open = MessageBox.Show(
                "Le SDK .NET est introuvable sur cette machine.\n\n" +
                "SIRIUS Admin compile la version client avec « dotnet publish » : installez le SDK .NET 8 " +
                "(ou supérieur), puis relancez l'atelier.\n\nOuvrir la page de téléchargement ?",
                "SIRIUS Admin", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (open == MessageBoxResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/download") { UseShellExecute = true });
                }
                catch
                {
                    // Ouverture du navigateur best-effort.
                }
            }

            return;
        }

        var output = OutputBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(output))
            output = DefaultOutputPath();

        _building = true;
        BuildButton.IsEnabled = false;

        ItemsList.IsEnabled = false;

        try
        {
            LogBox.Clear();
            AppendLog($"SDK .NET détecté : {sdk}");
            AppendLog(string.Empty);

            var progress = new Progress<string>(AppendLog);
            var exe = await ClientBuilder.BuildAsync(ProjectBox.Text?.Trim(), items, output, progress);

            AppendLog(string.Empty);
            AppendLog($"Terminé. Client autonome : {exe}");
            SaveState();

            MessageBox.Show(
                $"Version client compilée :\n{exe}\n\nElle contient les fichiers choisis dans l'exécutable.",
                "SIRIUS Admin", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppendLog("ERREUR : " + ex.Message);
            MessageBox.Show(ex.Message, "SIRIUS Admin", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _building = false;
            BuildButton.IsEnabled = true;
            ItemsList.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------
    // Publication sur Supabase
    // ------------------------------------------------------------------

    private async void Publish_Click(object sender, RoutedEventArgs e)
    {
        var items = Items.Where(i => i.IsValid).ToList();
        if (items.Count == 0)
        {
            MessageBox.Show("Ajoutez au moins une fiche avec un titre.", "SIRIUS Admin",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        PublishButton.IsEnabled = false;
        BuildButton.IsEnabled = false;

        var role = SupabasePublisher.InspectRole(CloudKeyBox.Password);
        AppendLog($"Clé utilisée : {role ?? "non reconnue"}");

        if (role is not "service_role")
        {
            var proceed = MessageBox.Show(
                "La clé saisie n'est pas une clé « service_role » : elle n'a pas le droit d'écrire tant que " +
                "les politiques RLS ne l'autorisent pas.\n\n" +
                "• collez la clé service_role (Project Settings → API → service_role), ou\n" +
                "• activez le bloc « écriture » de supabase/installation.sql dans Supabase.\n\n" +
                "Continuer malgré tout ?",
                "SIRIUS Admin", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (proceed != MessageBoxResult.Yes)
            {
                PublishButton.IsEnabled = true;
                BuildButton.IsEnabled = true;
                return;
            }
        }

        try
        {
            LogBox.Clear();
            AppendLog("=== Publication sur Supabase ===");

            await SupabasePublisher.EnsureBucketAsync(CloudUrlBox.Text, CloudKeyBox.Password);
            AppendLog("Bucket « sirius » accessible.");

            var progress = new Progress<string>(AppendLog);
            var count = await SupabasePublisher.PublishAsync(
                CloudUrlBox.Text, CloudKeyBox.Password, items, progress);

            SaveState();

            AppendLog($"Terminé : {count} fiche(s) publiée(s).");
            MessageBox.Show(
                $"{count} fiche(s) publiée(s) sur le catalogue en ligne.\n\n" +
                "Le client les affichera au prochain démarrage (ou via Paramètres → Synchroniser).",
                "SIRIUS Admin", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppendLog("ERREUR : " + ex.Message);
            MessageBox.Show(ex.Message, "SIRIUS Admin", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            PublishButton.IsEnabled = true;
            BuildButton.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------
    // État persistant
    // ------------------------------------------------------------------

    private string? SolutionRoot()
    {
        var folder = AppContext.BaseDirectory;
        for (var i = 0; i < 10 && !string.IsNullOrWhiteSpace(folder); i++)
        {
            if (ClientBuilder.LooksLikeSolution(folder))
                return folder;

            folder = Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar));
        }

        return null;
    }

    private static string DefaultOutputPath()
        => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory,
            "Sirius-Personnalise.exe");

    private void UpdateOutputDefault()
    {
        if (!string.IsNullOrWhiteSpace(OutputBox.Text))
            return;

        var root = ProjectBox.Text?.Trim();
        OutputBox.Text = ClientBuilder.LooksLikeSolution(root)
            ? Path.Combine(root!, "FINAL", "Sirius-Personnalise.exe")
            : DefaultOutputPath();
    }

    private void LoadState()
    {
        try
        {
            var root = SolutionRoot();
            if (root is not null)
                ProjectBox.Text = root;

            if (File.Exists(_statePath))
            {
                var json = File.ReadAllText(_statePath);
                var state = JsonSerializer.Deserialize<AdminState>(json);
                if (state is not null)
                {
                    if (!string.IsNullOrWhiteSpace(state.ProjectRoot) && ClientBuilder.LooksLikeSolution(state.ProjectRoot))
                        ProjectBox.Text = state.ProjectRoot;

                    if (!string.IsNullOrWhiteSpace(state.OutputPath))
                        OutputBox.Text = state.OutputPath;

                    foreach (var stored in state.Items)
                    {
                        Items.Add(new AdminItem
                        {
                            Title = stored.Title,
                            Category = stored.Category,
                            Description = stored.Description,
                            TorrentPath = stored.TorrentPath,
                            FilePath = stored.FilePath ?? string.Empty,
                            CoverPath = stored.CoverPath,
                            Featured = stored.Featured,
                            Niveau = stored.Niveau <= 0 ? 1 : stored.Niveau,
                            PublishedId = stored.PublishedId
                        });
                    }
                }
            }

            CloudUrlBox.Text = SiriusCloud.Url;
            CloudKeyBox.Password = SiriusCloud.AnonKey;

            if (File.Exists(_statePath))
            {
                var json = File.ReadAllText(_statePath);
                var state = JsonSerializer.Deserialize<AdminState>(json);
                if (state is not null)
                {
                    if (!string.IsNullOrWhiteSpace(state.CloudUrl))
                        CloudUrlBox.Text = state.CloudUrl;

                    // La clé n'est volontairement pas restaurée depuis le disque.
                }
            }

            UpdateOutputDefault();
            RefreshCloudRole();
        }
        catch (Exception ex)
        {
            AppendLog("État précédent illisible : " + ex.Message);
        }
    }

    private void SaveState()
    {
        try
        {
            var directory = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            var state = new AdminState
            {
                ProjectRoot = ProjectBox.Text,
                OutputPath = OutputBox.Text,
                CloudUrl = CloudUrlBox.Text,
                Items = Items.Select(i => new AdminItemState
                {
                    Title = i.Title,
                    Category = i.Category,
                    Description = i.Description,
                    TorrentPath = i.TorrentPath,
                    FilePath = i.FilePath,
                    CoverPath = i.CoverPath,
                    Featured = i.Featured,
                    Niveau = i.Niveau,
                    PublishedId = i.PublishedId
                }).ToList()
            };

            File.WriteAllText(_statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // La sauvegarde de l'état est best-effort.
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        SaveState();
        base.OnClosed(e);
    }

    private void AppendLog(string message)
    {
        LogBox.AppendText(message + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private sealed class AdminState
    {
        public string? ProjectRoot { get; set; }
        public string? OutputPath { get; set; }
        public string? CloudUrl { get; set; }
        public List<AdminItemState> Items { get; set; } = new();
    }

    private sealed class AdminItemState
    {
        public string Title { get; set; } = string.Empty;
        public string? PublishedId { get; set; }
        public string Category { get; set; } = "Jeu vidéo";
        public string Description { get; set; } = string.Empty;
        public string TorrentPath { get; set; } = string.Empty;
        public string? FilePath { get; set; }
        public string CoverPath { get; set; } = string.Empty;
        public bool Featured { get; set; } = true;
        public int Niveau { get; set; } = 1;
    }
}
