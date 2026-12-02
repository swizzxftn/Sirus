using Sirius.Core.Models;

namespace Sirius.Core.Services;

/// <summary>
/// Catalogue local de démonstration. Aucun de ces éléments ne prétend être
/// un vrai téléchargement : un torrent légal doit être associé par l'utilisateur.
/// </summary>
public sealed class CatalogService
{
    private readonly IReadOnlyList<CatalogItem> _items = new List<CatalogItem>
    {
        new()
        {
            Id = "gta-vi",
            Title = "Grand Theft Auto VI",
            Category = "Jeu vidéo",
            Description =
                "Jason et Lucia, deux amoureux inséparables, tentent un braquage qui bascule et les jette sur les routes " +
                "de l'État de Leonida : du quartier de Vice City aux plages de l'archipel, chaque planque devient une " +
                "poursuite. Fiche de démonstration : SIRIUS ne fournit aucun média. Associez un fichier .torrent ou un " +
                "lien magnet dont la distribution est autorisée, puis lancez INSTALLER pour un téléchargement réel " +
                "exécuté par le moteur embarqué.",
            CoverPath = "Assets/Covers/gta-vi.jpg",
            License = "Aucun média fourni — source BitTorrent à associer",
            IsDemo = true,
            IsFeatured = true
        }
    };

    public IReadOnlyList<CatalogItem> GetAll() => _items;

    public IReadOnlyList<CatalogItem> GetFeatured() => _items.Where(i => i.IsFeatured).ToList();

    public CatalogItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);
}