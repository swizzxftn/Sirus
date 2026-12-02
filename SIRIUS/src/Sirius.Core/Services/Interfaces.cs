using Sirius.Core.Models;

namespace Sirius.Core.Services;

public interface IAccountService
{
    AccountStatus Current { get; }
}

public interface IReferenceBandwidthProvider
{
    /// <summary>
    /// Retourne le débit de référence estimé en octets/s (0 si inconnu).
    /// </summary>
    long GetReferenceBytesPerSecond();
}

public interface ISpeedLimitTarget
{
    Task ApplyRateLimitsAsync(int downloadBytesPerSecond, int uploadBytesPerSecond);
    long TotalDownloadRate { get; }
    long TotalUploadRate { get; }
    int ActiveDownloads { get; }
    int TotalDownloads { get; }
}

public interface INotificationService
{
    void Info(string title, string message);
    void Success(string title, string message);
    void Error(string title, string message);
}

public sealed class AccountService : IAccountService
{
    // L'architecture est prête pour Premium, mais aucun paiement ou abonnement
    // n'est actif dans cette version. L'utilisateur reste donc Sirius Free.
    public AccountStatus Current { get; } = new()
    {
        DisplayName = "Explorateur Sirius",
        Plan = SiriusPlan.Free
    };
}