namespace Sirius.Core.Common;

/// <summary>
/// Comparaison de numéros de version écrits en texte (« 1.0.42 », « v2.1.0-rc1 »).
/// Utilisé par la mise à jour automatique pour décider s'il faut télécharger.
/// </summary>
public static class VersionTexte
{
    /// <summary>Vrai si <paramref name="candidate"/> est strictement plus récente.</summary>
    public static bool EstPlusRecente(string? candidate, string? actuelle)
    {
        var a = Lire(candidate);
        var b = Lire(actuelle);
        return a is not null && b is not null && a > b;
    }

    /// <summary>Lit un numéro de version, ou renvoie null s'il est illisible.</summary>
    public static Version? Lire(string? texte)
    {
        var propre = (texte ?? string.Empty).Trim().TrimStart('v', 'V');
        if (propre.Length == 0)
            return null;

        // « 1.0.42-beta » ou « 1.0.42+sha » : seule la partie chiffrée compte.
        var fin = propre.IndexOfAny(['-', '+', ' ']);
        if (fin > 0)
            propre = propre[..fin];

        return Version.TryParse(propre, out var version) ? version : null;
    }
}
