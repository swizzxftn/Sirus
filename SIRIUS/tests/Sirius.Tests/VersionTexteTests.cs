using Sirius.Core.Common;
using Xunit;

namespace Sirius.Tests;

public sealed class VersionTexteTests
{
    [Theory]
    [InlineData("1.0.43", "1.0.42", true)]
    [InlineData("1.0.42", "1.0.42", false)]
    [InlineData("1.0.41", "1.0.42", false)]
    [InlineData("1.1.0", "1.0.99", true)]
    [InlineData("2.0.0", "1.9.9", true)]
    [InlineData("2.10", "1.0.57", true)]
    [InlineData("2.10.3", "2.10", true)]
    [InlineData("2.10", "2.10.3", false)]
    [InlineData("v1.0.9", "1.0.8", true)]
    [InlineData("1.0.10-beta", "1.0.9", true)]
    [InlineData("1.0.9+sha.abc", "1.0.9", false)]
    public void Compare_des_versions_ecrites_en_texte(string candidate, string actuelle, bool attendu)
        => Assert.Equal(attendu, VersionTexte.EstPlusRecente(candidate, actuelle));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nightly")]
    public void Une_version_illisible_ne_declenche_rien(string texte)
    {
        Assert.Null(VersionTexte.Lire(texte));
        Assert.False(VersionTexte.EstPlusRecente(texte, "1.0.1"));
        Assert.False(VersionTexte.EstPlusRecente("1.0.2", texte));
    }
}
