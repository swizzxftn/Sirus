namespace Sirius.Core.Common;

/// <summary>
/// Noms des paliers d'abonnement, écrits une seule fois pour toute
/// l'application : 1 = Basic, 2 = Plus, 3 = Max.
///
/// La base garde la colonne numérique <c>niveau</c> (1 à 3) : seuls les
/// libellés changent ici, donc rien à migrer côté Supabase.
/// </summary>
public static class TierNames
{
    /// <summary>Nom court, pour un badge : « BASIC », « PLUS », « MAX ».</summary>
    public static string Badge(int tier) => tier switch
    {
        1 => "BASIC",
        2 => "PLUS",
        3 => "MAX",
        _ => "LIBRE"
    };

    /// <summary>Nom seul : « Basic », « Plus », « Max ».</summary>
    public static string Short(int tier) => tier switch
    {
        1 => "Basic",
        2 => "Plus",
        3 => "Max",
        _ => "Libre"
    };

    /// <summary>Libellé complet, pour un menu ou une fiche.</summary>
    public static string Label(int tier) => tier switch
    {
        1 => "Basic — petits jeux",
        2 => "Plus — petits et moyens jeux",
        3 => "Max — tous les jeux",
        _ => "Aucun abonnement"
    };

    /// <summary>Formulation utilisée dans les messages d'erreur.</summary>
    public static string Requirement(int tier) => tier switch
    {
        1 => "l'abonnement Basic",
        2 => "l'abonnement Plus",
        3 => "l'abonnement Max",
        _ => "un abonnement actif"
    };
}
