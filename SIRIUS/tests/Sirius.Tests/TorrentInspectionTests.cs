using System.Text;
using Sirius.Core.Models;
using Sirius.Core.Services;
using Sirius.Torrenting;
using Xunit;

namespace Sirius.Tests;

public sealed class TorrentInspectionTests
{
    /// <summary>Construit un .torrent v1 minimal valide (un fichier, une pièce).</summary>
    private static byte[] BuildSingleFileTorrent(string name, long length, int pieceLength)
    {
        using var stream = new MemoryStream();

        void Write(string text) => stream.Write(Encoding.ASCII.GetBytes(text));
        void WriteBytes(byte[] bytes) => stream.Write(bytes);

        Write("d4:infod");
        Write($"6:lengthi{length}e");
        Write($"4:name{Encoding.UTF8.GetByteCount(name)}:{name}");
        Write($"12:piece lengthi{pieceLength}e");
        Write("6:pieces20:");
        WriteBytes(new byte[20]);   // une pièce de 20 octets (SHA-1 factice)
        Write("ee");

        return stream.ToArray();
    }

    [Fact]
    public async Task InspectAsync_ReadsMetadataWithoutDownloading()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sirius-test-{Guid.NewGuid():N}.torrent");
        await File.WriteAllBytesAsync(path, BuildSingleFileTorrent("sun-test.bin", 16384, 16384));

        try
        {
            var preview = await TorrentEngine.InspectAsync(path);

            Assert.Equal("sun-test.bin", preview.Name);
            Assert.Equal(16384, preview.SizeBytes);
            Assert.Equal(1, preview.FileCount);
            Assert.False(string.IsNullOrWhiteSpace(preview.InfoHash));
            Assert.Equal(40, preview.InfoHash.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task InspectAsync_ThrowsForMissingFile()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.torrent");
        await Assert.ThrowsAsync<FileNotFoundException>(() => TorrentEngine.InspectAsync(missing));
    }

    [Fact]
    public void Catalog_StartsEmpty_NoDemoItem()
    {
        // Le catalogue du client est celui du serveur : aucune fiche inventée.
        var catalog = new CatalogService();

        Assert.Empty(catalog.GetAll());
        Assert.Empty(catalog.GetFeatured());
    }

    [Fact]
    public void Catalog_ReflectsServerList_IncludingEmpty()
    {
        var catalog = new CatalogService();
        catalog.Replace(new List<CatalogItem>
        {
            new() { Id = "jeu-a", Title = "Jeu A", CoverPath = "https://exemple.test/cover.jpg", IsFeatured = true },
            new() { Id = "jeu-b", Title = "Jeu B", CoverPath = "https://exemple.test/cover-b.jpg" }
        });

        Assert.Equal(2, catalog.Count);
        Assert.Single(catalog.GetFeatured());

        // Le serveur ne publie plus rien : le client n'affiche plus rien.
        catalog.Replace(Array.Empty<CatalogItem>());
        Assert.Empty(catalog.GetAll());
        Assert.Empty(catalog.GetFeatured());
    }

    [Fact]
    public void Catalog_UsesBundledItemsWhenProvided()
    {
        var bundled = new List<CatalogItem>
        {
            new() { Id = "item-1", Title = "Fiche embarquée", CoverPath = "Assets/Bundled/item-1/cover.jpg", IsFeatured = true }
        };

        var catalog = new CatalogService(bundled);

        Assert.Single(catalog.GetAll());
        Assert.Equal("Fiche embarquée", catalog.GetAll()[0].Title);
        Assert.Single(catalog.GetFeatured());
    }
}