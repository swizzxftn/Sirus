using Sirius.Core.Configuration;
using Sirius.Core.Models;
using System.Net.NetworkInformation;

namespace Sirius.Core.Services;

public sealed class NetworkReferenceBandwidthProvider : IReferenceBandwidthProvider
{
    private long _cached;
    private DateTime _cachedAt;

    public long GetReferenceBytesPerSecond()
    {
        if (_cached > 0 && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(5))
            return _cached;

        long bestBitsPerSecond = 0;
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                if (nic.Speed > bestBitsPerSecond)
                    bestBitsPerSecond = nic.Speed;
            }
        }
        catch
        {
            // Certaines cartes réseau virtuelles exposent une vitesse invalide.
        }

        // Repli raisonnable si la vitesse négociée n'est pas exposée (Wi-Fi/VPN).
        if (bestBitsPerSecond <= 0)
            bestBitsPerSecond = 100L * 1000 * 1000;

        _cached = Math.Max(64 * 1024, bestBitsPerSecond / 8);
        _cachedAt = DateTime.UtcNow;
        return _cached;
    }
}

/// <summary>
/// Le moteur tourne toujours sans limite : SIRIUS n'applique ni plafond, ni
/// pourcentage de débit. 0 signifie « illimité » côté MonoTorrent.
/// </summary>
public sealed class SpeedLimitService
{
    private readonly SettingsService _settings;
    private readonly IAccountService _account;
    private readonly IReferenceBandwidthProvider _reference;
    private ISpeedLimitTarget? _target;

    public SpeedLimitService(SettingsService settings, IAccountService account, IReferenceBandwidthProvider reference)
    {
        _settings = settings;
        _account = account;
        _reference = reference;
        _settings.SettingsChanged += async (_, _) => await ApplyAsync();
    }

    public void Attach(ISpeedLimitTarget target)
    {
        _target = target;
    }

    public long ReferenceBytesPerSecond
    {
        get
        {
            var configured = _settings.Current.ReferenceBandwidthMbps;
            return configured > 0
                ? (long)(configured * 1000 * 1000 / 8)
                : _reference.GetReferenceBytesPerSecond();
        }
    }

    /// <summary>SIRIUS ne bride jamais le moteur : aucune limite, aucun pourcentage.</summary>
    public int DownloadLimitBytesPerSecond => 0;

    public int UploadLimitBytesPerSecond => 0;

    public string DescribeDownloadLimit() => "Aucune limite — débit maximal";

    public async Task ApplyAsync()
    {
        if (_target is null)
            return;

        try
        {
            await _target.ApplyRateLimitsAsync(DownloadLimitBytesPerSecond, UploadLimitBytesPerSecond).ConfigureAwait(false);
        }
        catch
        {
            // Une modification de limite ne doit jamais interrompre l'application.
        }
    }
}

internal static class ByteFormatter
{
    public static string FormatSpeed(long bytesPerSecond) => Common.ByteFormatter.FormatSpeed(bytesPerSecond);
}