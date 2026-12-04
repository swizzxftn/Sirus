using Sirius.Core.Common;
using Sirius.Core.Configuration;
using Sirius.Core.Models;

namespace Sirius.Core.Storage;

public sealed class LibraryService
{
    private readonly JsonStore<List<LibraryEntry>> _store;
    private readonly object _sync = new();
    private List<LibraryEntry> _entries;

    public LibraryService()
    {
        _store = new JsonStore<List<LibraryEntry>>(AppPaths.LibraryFile);
        _entries = _store.Load();
    }

    public IReadOnlyList<LibraryEntry> GetAll()
    {
        lock (_sync)
            return _entries.OrderByDescending(e => e.CompletedUtc).ToList();
    }

    public void AddOrUpdate(LibraryEntry entry)
    {
        lock (_sync)
        {
            var existing = _entries.FirstOrDefault(e =>
                (!string.IsNullOrEmpty(entry.InfoHash) && e.InfoHash == entry.InfoHash) ||
                string.Equals(e.Location, entry.Location, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
                _entries.Remove(existing);

            _entries.Add(entry);
            _store.Save(_entries);
        }
    }

    public void Remove(Guid id)
    {
        lock (_sync)
        {
            _entries.RemoveAll(e => e.Id == id);
            _store.Save(_entries);
        }
    }
}

public sealed class DownloadsRepository
{
    private readonly JsonStore<List<DownloadRecord>> _store;
    private readonly object _sync = new();
    private List<DownloadRecord> _records;

    public DownloadsRepository()
    {
        _store = new JsonStore<List<DownloadRecord>>(AppPaths.DownloadsFile);
        _records = _store.Load();
    }

    public IReadOnlyList<DownloadRecord> GetAll()
    {
        lock (_sync)
            return _records.Select(Clone).ToList();
    }

    public DownloadRecord? Get(Guid id)
    {
        lock (_sync)
            return _records.Where(r => r.Id == id).Select(Clone).FirstOrDefault();
    }

    public void Add(DownloadRecord record)
    {
        lock (_sync)
        {
            _records.RemoveAll(r => r.Id == record.Id);
            _records.Add(Clone(record));
            _store.Save(_records);
        }
    }

    public void Update(DownloadRecord record)
    {
        lock (_sync)
        {
            var index = _records.FindIndex(r => r.Id == record.Id);
            if (index >= 0)
                _records[index] = Clone(record);
            else
                _records.Add(Clone(record));
            _store.Save(_records);
        }
    }

    public void Remove(Guid id)
    {
        lock (_sync)
        {
            _records.RemoveAll(r => r.Id == id);
            _store.Save(_records);
        }
    }

    private static DownloadRecord Clone(DownloadRecord r) => new()
    {
        Id = r.Id,
        DisplayName = r.DisplayName,
        CatalogItemId = r.CatalogItemId,
        TorrentFilePath = r.TorrentFilePath,
        MagnetUri = r.MagnetUri,
        SavePath = r.SavePath,
        TotalBytes = r.TotalBytes,
        DownloadedBytes = r.DownloadedBytes,
        AddedUtc = r.AddedUtc,
        CompletedUtc = r.CompletedUtc,
        Completed = r.Completed,
        AutoStart = r.AutoStart,
        PausedByUser = r.PausedByUser
    };
}

public sealed class CatalogLinkService
{
    private readonly JsonStore<List<TorrentAssociation>> _store;
    private List<TorrentAssociation> _links;

    public CatalogLinkService()
    {
        _store = new JsonStore<List<TorrentAssociation>>(AppPaths.CatalogLinksFile);
        _links = _store.Load();
    }

    public TorrentAssociation? Get(string catalogItemId)
        => _links.FirstOrDefault(l => l.CatalogItemId == catalogItemId);

    /// <summary>Toutes les associations connues (fiche → .torrent / magnet).</summary>
    public IReadOnlyList<TorrentAssociation> All => _links;

    public void Set(TorrentAssociation association)
    {
        _links.RemoveAll(l => l.CatalogItemId == association.CatalogItemId);
        _links.Add(association);
        _store.Save(_links);
    }

    public void Remove(string catalogItemId)
    {
        _links.RemoveAll(l => l.CatalogItemId == catalogItemId);
        _store.Save(_links);
    }
}

public sealed class RecentService
{
    private readonly JsonStore<List<RecentItem>> _store;
    private List<RecentItem> _items;

    public RecentService()
    {
        _store = new JsonStore<List<RecentItem>>(AppPaths.RecentFile);
        _items = _store.Load();
    }

    public IReadOnlyList<RecentItem> GetAll()
        => _items.OrderByDescending(i => i.ViewedUtc).Take(12).ToList();

    public void MarkViewed(string catalogItemId)
    {
        _items.RemoveAll(i => i.CatalogItemId == catalogItemId);
        _items.Insert(0, new RecentItem { CatalogItemId = catalogItemId, ViewedUtc = DateTime.UtcNow });
        if (_items.Count > 20)
            _items = _items.Take(20).ToList();
        _store.Save(_items);
    }
}

public sealed class StorageService
{
    public long GetCacheSizeBytes()
    {
        try
        {
            if (!Directory.Exists(AppPaths.CacheDirectory))
                return 0;

            return new DirectoryInfo(AppPaths.CacheDirectory)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(f => f.Length);
        }
        catch
        {
            return 0;
        }
    }

    public void ClearCache()
    {
        if (!Directory.Exists(AppPaths.CacheDirectory))
            return;

        foreach (var file in Directory.EnumerateFiles(AppPaths.CacheDirectory, "*", SearchOption.AllDirectories))
        {
            try { File.Delete(file); }
            catch { /* un fichier verrouillé par le moteur est ignoré */ }
        }
    }

    public bool HasEnoughSpace(string directory, long requiredBytes)
    {
        if (requiredBytes <= 0)
            return true;

        try
        {
            Directory.CreateDirectory(directory);
            var root = Path.GetPathRoot(Path.GetFullPath(directory));
            if (string.IsNullOrEmpty(root))
                return true;

            var drive = new DriveInfo(root);
            // Marge de 256 Mio pour les fichiers temporaires et les métadonnées.
            return drive.AvailableFreeSpace >= requiredBytes + 256L * 1024 * 1024;
        }
        catch
        {
            return true;
        }
    }
}

public static class SizeHelper
{
    public static string Format(long bytes) => ByteFormatter.Format(bytes);
}