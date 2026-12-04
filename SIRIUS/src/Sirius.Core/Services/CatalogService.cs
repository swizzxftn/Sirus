using Sirius.Core.Models;

namespace Sirius.Core.Services;

/// <summary>
/// Catalogue affiché par le client. Il est alimenté par le serveur (table
/// <c>catalogue</c> de Supabase) : le client montre exactement ce que
/// l'administration a publié, sans fiche de démonstration ajoutée.
/// </summary>
public sealed class CatalogService
{
    private IReadOnlyList<CatalogItem> _items;

    /// <param name="bundled">
    /// Fiches embarquées dans l'exécutable (facultatif). Si la liste est vide,
    /// le catalogue démarre vide et se remplit avec celui du serveur.
    /// </param>
    public CatalogService(IEnumerable<CatalogItem>? bundled = null)
    {
        _items = bundled?.ToList() ?? new List<CatalogItem>();
    }

    /// <summary>Émis quand le catalogue change (synchronisation en ligne).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Remplace les fiches par celles du serveur : aucune fiche locale n'est
    /// conservée, le client affiche donc exactement le catalogue publié.
    /// </summary>
    public void Replace(IEnumerable<CatalogItem> items)
    {
        _items = items.ToList();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<CatalogItem> GetAll() => _items;

    public int Count => _items.Count;

    public IReadOnlyList<CatalogItem> GetFeatured() => _items.Where(i => i.IsFeatured).ToList();

    public CatalogItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);
}