using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Xunit;

namespace Sirius.Tests;

public sealed class SettingsAndStorageTests
{
    [Fact]
    public void Normalize_ClampsInvalidValues()
    {
        var settings = new AppSettings
        {
            MaxConcurrentDownloads = 99,
            DownloadLimitKbps = -10,
            UploadLimitKbps = -5,
            FreeBandwidthPercent = 200,
            ReferenceBandwidthMbps = -3
        };

        settings.Normalize();

        Assert.Equal(10, settings.MaxConcurrentDownloads);
        Assert.Equal(0, settings.DownloadLimitKbps);
        Assert.Equal(0, settings.UploadLimitKbps);
        Assert.Equal(100, settings.FreeBandwidthPercent);
        Assert.Equal(0, settings.ReferenceBandwidthMbps);
    }

    [Fact]
    public void SettingsService_PersistsAcrossInstances()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sirius-test-{Guid.NewGuid():N}.json");

        try
        {
            var first = new SettingsService(path);
            first.Update(s =>
            {
                s.DownloadLimitKbps = 2048;
                s.MaxConcurrentDownloads = 4;
                s.ReducedAnimations = true;
            });

            var second = new SettingsService(path);

            Assert.Equal(2048, second.Current.DownloadLimitKbps);
            Assert.Equal(4, second.Current.MaxConcurrentDownloads);
            Assert.True(second.Current.ReducedAnimations);
            Assert.False(string.IsNullOrWhiteSpace(second.Current.DownloadDirectory));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void JsonStore_RoundTripsLibraryEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sirius-library-{Guid.NewGuid():N}.json");

        try
        {
            var store = new JsonStore<List<LibraryEntry>>(path);
            store.Save(new List<LibraryEntry>
            {
                new()
                {
                    Name = "Exemple",
                    SizeBytes = 123456,
                    CompletedUtc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                    Location = @"C:\Users\Public\Downloads\SIRIUS\Exemple",
                    InfoHash = "0123456789abcdef"
                }
            });

            var loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("Exemple", loaded[0].Name);
            Assert.Equal(123456, loaded[0].SizeBytes);
            Assert.Equal("0123456789abcdef", loaded[0].InfoHash);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void JsonStore_ReturnsDefaultWhenFileIsCorrupted()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sirius-corrupt-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not valid json ");

        try
        {
            var store = new JsonStore<AppSettings>(path);
            var settings = store.Load();
            Assert.NotNull(settings);
        }
        finally
        {
            File.Delete(path);
        }
    }
}