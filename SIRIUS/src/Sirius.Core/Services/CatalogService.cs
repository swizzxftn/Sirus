using Sirius.Core.Models;

namespace Sirius.Core.Services;

/// <summary>
/// Catalogue local. Par défaut il contient une fiche unique ; SIRIUS Admin peut
/// embarquer ses propres fiches (visuels et fichiers .torrent) dans l'exécutable.
/// </summary>
public sealed class CatalogService
{
    private IReadOnlyList<CatalogItem> _items;

    /// <param name="bundled">
    /// Fiches embarquées par SIRIUS Admin. Si nulles ou vides, le catalogue
    /// par défaut (une seule fiche) est utilisé.
    /// </param>
    public CatalogService(IEnumerable<CatalogItem>? bundled = null)
    {
        _items = bundled?.ToList() is { Count: > 0 } items ? items : DefaultItems;
    }

    private static readonly IReadOnlyList<CatalogItem> DefaultItems = new List<CatalogItem>
    {
        new()
        {
            Id = "gta-vi",
            Title = "Grand Theft Auto VI",
            Category = "Jeu vidéo",
            Description =
                "Jason et Lucia, deux amoureux inséparables, tentent un braquage qui bascule et les jette sur les routes " +
                "de l'État de Leonida : du quartier de Vice City aux plages de l'archipel, chaque planque devient une " +
                "poursuite. Associez un fichier .torrent ou un lien magnet dont la distribution est autorisée, puis " +
                "lancez INSTALLER : le téléchargement est réellement exécuté par le moteur embarqué.",
            CoverPath = "Assets/Covers/gta-vi.jpg",
            License = "Aucun média fourni — source BitTorrent à associer",
            IsFeatured = true
        }
    };

    /// <summary>Émis quand le catalogue change (synchronisation en ligne).</summary>
    public event EventHandler? Changed;

    /// <summary>Remplace les fiches par celles d'un catalogue distant.</summary>
    public void Replace(IEnumerable<CatalogItem> items)
    {
        var list = items.ToList();
        if (list.Count == 0)
            return;

        _items = list;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<CatalogItem> GetAll() => _items;

    public int Count => _items.Count;

    public IReadOnlyList<CatalogItem> GetFeatured() => _items.Where(i => i.IsFeatured).ToList();

    public CatalogItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);
}