using Sirius.Core.Models;
using Xunit;

namespace Sirius.Tests;

/// <summary>
/// Une fiche « à venir » ne doit jamais être installable, et une date mal saisie
/// ne doit jamais produire un compte à rebours impossible à lever.
/// </summary>
public sealed class CompteAReboursTests
{
    [Fact]
    public void Une_fiche_annoncee_n_est_pas_sortie()
    {
        var fiche = new CatalogItem
        {
            Title = "Marvel's Iron Man",
            Countdown = true,
            ReleaseDateUtc = DateTime.UtcNow.AddDays(10)
        };

        Assert.True(fiche.IsComingSoon);
        Assert.InRange(fiche.DaysUntilRelease, 10, 11);
    }

    [Fact]
    public void La_date_atteinte_rend_la_fiche_installable()
    {
        var fiche = new CatalogItem
        {
            Countdown = true,
            ReleaseDateUtc = DateTime.UtcNow.AddMinutes(-1)
        };

        Assert.False(fiche.IsComingSoon);
        Assert.Equal(0, fiche.DaysUntilRelease);
    }

    [Fact]
    public void Sans_interrupteur_la_fiche_reste_installable()
    {
        var fiche = new CatalogItem
        {
            ReleaseDateUtc = DateTime.UtcNow.AddDays(30)
        };

        Assert.False(fiche.IsComingSoon);
    }

    [Fact]
    public void Sans_date_aucun_compte_a_rebours()
    {
        var fiche = new CatalogItem { Countdown = true };

        Assert.False(fiche.IsComingSoon);
        Assert.Equal(0, fiche.DaysUntilRelease);
    }
}
