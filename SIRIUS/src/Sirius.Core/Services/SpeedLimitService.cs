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
/// Calcule les limites Sirius Free/Premium et les applique à chaud au moteur.
/// 0 signifie « illimité » côté MonoTorrent.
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

    public int DownloadLimitBytesPerSecond
    {
        get
        {
            // Mode débit maximal : on ne bride rien, même en Sirius Free.
            if (_settings.Current.TurboMode)
                return 0;

            var manual = _settings.Current.DownloadLimitKbps;
            if (manual > 0)
                return checked(manual * 1024);

            // Premium supprime la limitation artificielle Sirius.
            if (_account.Current.IsPremium)
                return 0;

            var percent = Math.Clamp(_settings.Current.FreeBandwidthPercent, 10, 100);
            var limit = ReferenceBytesPerSecond * percent / 100;
            return (int)Math.Clamp(limit, 16 * 1024, int.MaxValue - 1);
        }
    }

    public int UploadLimitBytesPerSecond
    {
        get
        {
            if (_settings.Current.TurboMode)
                return 0;

            var manual = _settings.Current.UploadLimitKbps;
            return manual > 0 ? checked(manual * 1024) : 0;
        }
    }

    public string DescribeDownloadLimit()
    {
        var limit = DownloadLimitBytesPerSecond;
        if (limit == 0)
            return "Illimité (capacité réseau disponible)";

        var suffix = _settings.Current.TurboMode
            ? " — mode débit maximal"
            : _account.Current.IsPremium
                ? string.Empty
                : $" — {_settings.Current.FreeBandwidthPercent} % du débit de référence";
        return $"{ByteFormatter.FormatSpeed(limit)}{suffix}";
    }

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