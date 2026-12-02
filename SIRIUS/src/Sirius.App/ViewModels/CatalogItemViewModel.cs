using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class CatalogItemViewModel : ObservableObject
{
    public CatalogItemViewModel(CatalogItem item, TorrentAssociation? association)
    {
        Item = item;
        Association = association;
    }

    public CatalogItem Item { get; }
    public TorrentAssociation? Association { get; }

    public string Id => Item.Id;
    public string Title => Item.Title;
    public string Description => Item.Description;
    public string Category => Item.Category;
    public string CoverPath => Item.CoverPath;
    public string? License => Item.License;
    public bool IsDemo => Item.IsDemo;
    public bool IsFeatured => Item.IsFeatured;

    public bool HasTorrentSource => Association is { IsValid: true };

    public string SourceLabel => HasTorrentSource ? "Source BitTorrent associée" : "Démonstration — aucune source";

    public string SizeLabel => HasTorrentSource && Association?.SizeBytes is > 0
        ? ByteFormatter.Format(Association.SizeBytes.Value)
        : "—";

    public string DemoLabel => IsDemo ? "DÉMONSTRATION" : string.Empty;

    public string ShortInfoHash
    {
        get
        {
            var name = Association?.TorrentFilePath is { Length: > 0 } path
                ? System.IO.Path.GetFileName(path)
                : Association?.MagnetUri;
            return string.IsNullOrWhiteSpace(name) ? "Non associée" : name!;
        }
    }
}