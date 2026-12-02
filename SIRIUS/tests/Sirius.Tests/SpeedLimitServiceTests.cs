using Sirius.Core.Configuration;
using Sirius.Core.Services;
using Xunit;

namespace Sirius.Tests;

public sealed class SpeedLimitServiceTests
{
    private sealed class FixedReference : IReferenceBandwidthProvider
    {
        private readonly long _bytesPerSecond;
        public FixedReference(long bytesPerSecond) => _bytesPerSecond = bytesPerSecond;
        public long GetReferenceBytesPerSecond() => _bytesPerSecond;
    }

    private sealed class RecordingTarget : ISpeedLimitTarget
    {
        public int AppliedDownload { get; private set; }
        public int AppliedUpload { get; private set; }
        public long TotalDownloadRate => 0;
        public long TotalUploadRate => 0;
        public int ActiveDownloads => 0;
        public int TotalDownloads => 0;

        public Task ApplyRateLimitsAsync(int downloadBytesPerSecond, int uploadBytesPerSecond)
        {
            AppliedDownload = downloadBytesPerSecond;
            AppliedUpload = uploadBytesPerSecond;
            return Task.CompletedTask;
        }
    }

    private static string TempConfigPath()
        => Path.Combine(Path.GetTempPath(), $"sirius-speed-{Guid.NewGuid():N}.json");

    [Fact]
    public async Task FreePlan_AppliesSixtyPercentOfReferenceBandwidth()
    {
        var path = TempConfigPath();
        try
        {
            var settings = new SettingsService(path);
            settings.Update(s =>
            {
                s.FreeBandwidthPercent = 60;
                s.DownloadLimitKbps = 0;
                s.UploadLimitKbps = 0;
            });

            var service = new SpeedLimitService(settings, new AccountService(), new FixedReference(1_250_000));

            Assert.Equal(750_000, service.DownloadLimitBytesPerSecond);

            var target = new RecordingTarget();
            service.Attach(target);
            await service.ApplyAsync();

            Assert.Equal(750_000, target.AppliedDownload);
            Assert.Equal(0, target.AppliedUpload);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ManualLimit_OverridesFreeAllowance()
    {
        var path = TempConfigPath();
        try
        {
            var settings = new SettingsService(path);
            settings.Update(s => s.DownloadLimitKbps = 1000);

            var service = new SpeedLimitService(settings, new AccountService(), new FixedReference(1_250_000));

            Assert.Equal(1_024_000, service.DownloadLimitBytesPerSecond);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void Account_IsAlwaysFreeAndNoAuthenticationExists()
    {
        var account = new AccountService();

        Assert.False(account.Current.IsPremium);
        Assert.Equal("SIRIUS FREE", account.Current.PlanLabel);
    }
}