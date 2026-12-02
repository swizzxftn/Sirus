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
            Id = "nebula-observatory",
            Title = "Nébuleuse",
            Category = "Film d'animation • Démonstration",
            Description = "Une exploration visuelle des nuages interstellaires. Carte de démonstration : associez un fichier .torrent ou un magnet légal pour lancer un vrai téléchargement.",
            CoverPath = "Assets/Covers/nebula.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true,
            IsFeatured = true
        },
        new()
        {
            Id = "atlas-assets",
            Title = "Atlas",
            Category = "Ressources créatives • Démonstration",
            Description = "Une collection fictive de textures et de décors. Cette carte illustre le catalogue Sirius sans fournir de torrent.",
            CoverPath = "Assets/Covers/atlas.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true
        },
        new()
        {
            Id = "lyra-soundscapes",
            Title = "Lyra",
            Category = "Univers sonore • Démonstration",
            Description = "Paysages sonores imaginaires. Associez une source BitTorrent autorisée pour tester la page détaillée et le moteur.",
            CoverPath = "Assets/Covers/lyra.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true
        },
        new()
        {
            Id = "vega-journey",
            Title = "Vega",
            Category = "Jeu indépendant • Démonstration",
            Description = "Un voyage spatial fictif présenté sous forme de carte premium. Aucun installateur n'est fourni.",
            CoverPath = "Assets/Covers/vega.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true,
            IsFeatured = true
        },
        new()
        {
            Id = "nova-documentary",
            Title = "Nova",
            Category = "Documentaire • Démonstration",
            Description = "Un documentaire imaginaire sur les observatoires du futur. Les métadonnées torrent peuvent être associées localement.",
            CoverPath = "Assets/Covers/nova.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true
        },
        new()
        {
            Id = "pulsar-stills",
            Title = "Pulsar",
            Category = "Photographie • Démonstration",
            Description = "Une série fictive d'images astronomiques. Le bouton Installer reste inactif tant qu'aucun torrent valide n'est lié.",
            CoverPath = "Assets/Covers/pulsar.jpg",
            License = "Contenu de démonstration — aucun média inclus",
            IsDemo = true
        }
    };

    public IReadOnlyList<CatalogItem> GetAll() => _items;

    public IReadOnlyList<CatalogItem> GetFeatured() => _items.Where(i => i.IsFeatured).ToList();

    public CatalogItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);
}