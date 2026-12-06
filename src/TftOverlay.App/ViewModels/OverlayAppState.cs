using System.IO;
using System.Net.Http;
using System.Runtime;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;
using TftOverlay.Core.Storage;

namespace TftOverlay.App.ViewModels;

public sealed class OverlayAppState : IDisposable
{
    private readonly HttpClient _http;
    public AppPaths Paths { get; }
    public SettingsStore SettingsStore { get; }
    public CDragonSyncService CDragon { get; }
    public IconCacheService IconCache { get; }
    public RiotApiClient RiotApi { get; }
    public MetaCrawlerService MetaCrawler { get; }

    public AppSettings Settings { get; private set; } = new();
    public StaticCatalog Catalog { get; private set; } = new();
    public MetaSnapshot Snapshot { get; private set; } = new();
    public List<MetaComp> CustomComps { get; private set; } = [];
    public HashSet<string> PinnedCompIds { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public OverlayAppState(AppPaths? paths = null)
    {
        Paths = paths ?? new AppPaths();
        Paths.EnsureDirectories();

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        SettingsStore = new SettingsStore(Paths);
        CDragon = new CDragonSyncService(_http, Paths);
        IconCache = new IconCacheService(_http, Paths);
        RiotApi = new RiotApiClient(_http, new RiotRateLimiter());
        MetaCrawler = new MetaCrawlerService(RiotApi, Paths);
    }

    public async Task InitializeFromDiskAsync(CancellationToken ct = default)
    {
        Settings = await SettingsStore.LoadAsync(ct).ConfigureAwait(false);

        var targetSet = Settings.ActiveSetNumber;
        if (targetSet <= 0)
        {
            targetSet = DetectLatestCachedSet() ?? 0;
        }

        if (targetSet > 0)
        {
            Catalog = await JsonFileStore.LoadOrDefaultAsync(
                Paths.GetStaticCatalogPath(targetSet),
                static () => new StaticCatalog(),
                ct).ConfigureAwait(false);
        }

        if (Catalog.SetNumber > 0)
        {
            await LoadMetaAndCustomForSetAsync(Catalog.SetNumber, ct).ConfigureAwait(false);
        }
    }

    public async Task SyncCDragonAsync(
        int? preferredSetNumber = null,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        var requested = preferredSetNumber ?? (Settings.ActiveSetNumber > 0 ? Settings.ActiveSetNumber : null);
        Catalog = await CDragon.SyncAsync(requested, progress, ct).ConfigureAwait(false);

        await LoadMetaAndCustomForSetAsync(Catalog.SetNumber, ct).ConfigureAwait(false);

        // Prefetch only the 10 base components + icons used in active meta comps; remaining icons lazy-load on demand
        await IconCache.PrefetchScopedIconsAsync(Catalog, Snapshot, progress, ct).ConfigureAwait(false);
        await JsonFileStore.SaveAtomicAsync(Paths.GetStaticCatalogPath(Catalog.SetNumber), Catalog, ct)
            .ConfigureAwait(false);

        Settings.ActiveSetNumber = Catalog.SetNumber;
        await SettingsStore.SaveAsync(Settings, ct).ConfigureAwait(false);

        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
    }

    public async Task LoadMetaAndCustomForSetAsync(int setNumber, CancellationToken ct = default)
    {
        var metaPath = Paths.GetMetaSnapshotPath(setNumber);
        var loadedSnapshot = await JsonFileStore.LoadOrDefaultAsync<MetaSnapshot?>(metaPath, static () => null, ct)
            .ConfigureAwait(false);

        if (loadedSnapshot is null || loadedSnapshot.Comps.Count == 0)
        {
            loadedSnapshot = StarterMetaGenerator.Generate(Catalog);
            await JsonFileStore.SaveAtomicAsync(metaPath, loadedSnapshot, ct).ConfigureAwait(false);
        }

        Snapshot = loadedSnapshot;

        CustomComps = await JsonFileStore.LoadOrDefaultAsync(
            Paths.GetCustomCompsPath(setNumber),
            static () => new List<MetaComp>(),
            ct).ConfigureAwait(false);

        PinnedCompIds = Snapshot.Comps
            .Where(c => c.IsPinned)
            .Select(c => c.Id)
            .Concat(CustomComps.Where(c => c.IsPinned).Select(c => c.Id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task CrawlRiotMetaAsync(
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        var raw = await MetaCrawler.CrawlRankedMatchesAsync(
            Settings.Region,
            Settings.RiotApiKey,
            Catalog.SetNumber,
            Settings.MatchSampleSize,
            progress,
            ct).ConfigureAwait(false);

        if (raw.Matches.Count == 0)
        {
            throw new InvalidOperationException(
                $"Không tìm thấy trận Ranked TFT nào gần đây ở khu vực {Settings.Region}.");
        }

        if (Catalog.SetNumber <= 0 || raw.DetectedSetNumber != Catalog.SetNumber)
        {
            progress?.Report(new SyncProgress("SyncSet", 92, $"Phát hiện Set {raw.DetectedSetNumber} trên server — đang đồng bộ dữ liệu tĩnh..."));
            await SyncCDragonAsync(raw.DetectedSetNumber, progress, ct).ConfigureAwait(false);
        }

        progress?.Report(new SyncProgress("Cluster", 95, $"Đang gom cụm {raw.Matches.Count} trận Set {Catalog.SetNumber}..."));
        var snapshot = MetaClusteringService.BuildMetaSnapshot(raw.Matches, Catalog, Settings.Region, raw.LatestMatchUtc);

        if (snapshot.Comps.Count == 0)
        {
            throw new InvalidOperationException(
                $"Không đủ đội hình trùng khớp để gom cụm từ {raw.Matches.Count} trận. Hãy thử tăng số trận mẫu.");
        }

        foreach (var comp in snapshot.Comps)
        {
            comp.IsPinned = PinnedCompIds.Contains(comp.Id);
        }

        Snapshot = snapshot;
        await JsonFileStore.SaveAtomicAsync(Paths.GetMetaSnapshotPath(Catalog.SetNumber), Snapshot, ct)
            .ConfigureAwait(false);

        await IconCache.PrefetchScopedIconsAsync(Catalog, Snapshot, progress, ct).ConfigureAwait(false);
        await JsonFileStore.SaveAtomicAsync(Paths.GetStaticCatalogPath(Catalog.SetNumber), Catalog, ct)
            .ConfigureAwait(false);
    }

    public List<MetaComp> GetAllComps()
    {
        return CustomComps.Concat(Snapshot.Comps).ToList();
    }

    public async Task TogglePinAsync(MetaComp comp, CancellationToken ct = default)
    {
        comp.IsPinned = !comp.IsPinned;
        if (comp.IsPinned) PinnedCompIds.Add(comp.Id);
        else PinnedCompIds.Remove(comp.Id);

        if (comp.IsCustom)
        {
            await SaveCustomCompsAsync(ct).ConfigureAwait(false);
        }
        else if (Catalog.SetNumber > 0)
        {
            await JsonFileStore.SaveAtomicAsync(Paths.GetMetaSnapshotPath(Catalog.SetNumber), Snapshot, ct)
                .ConfigureAwait(false);
        }
    }

    public async Task SaveCustomCompAsync(MetaComp comp, CancellationToken ct = default)
    {
        comp.IsCustom = true;
        if (string.IsNullOrWhiteSpace(comp.TeamPlannerCode) && Catalog.SetNumber > 0)
        {
            comp.TeamPlannerCode = TeamPlannerCodeService.Encode(comp.Units, Catalog);
        }

        if (comp.ActiveTraits.Count == 0 && Catalog.SetNumber > 0)
        {
            comp.ActiveTraits = MetaClusteringService.ComputeActiveTraits(comp.Units, Catalog);
        }

        var idx = CustomComps.FindIndex(c => c.Id.Equals(comp.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) CustomComps[idx] = comp;
        else CustomComps.Insert(0, comp);

        await SaveCustomCompsAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteCustomCompAsync(string compId, CancellationToken ct = default)
    {
        CustomComps.RemoveAll(c => c.Id.Equals(compId, StringComparison.OrdinalIgnoreCase));
        await SaveCustomCompsAsync(ct).ConfigureAwait(false);
    }

    private Task SaveCustomCompsAsync(CancellationToken ct)
    {
        var setNum = Catalog.SetNumber > 0 ? Catalog.SetNumber : Math.Max(1, Settings.ActiveSetNumber);
        return JsonFileStore.SaveAtomicAsync(Paths.GetCustomCompsPath(setNum), CustomComps, ct);
    }

    private int? DetectLatestCachedSet()
    {
        if (!Directory.Exists(Paths.BaseDirectory)) return null;

        var sets = new List<int>();
        foreach (var file in Directory.EnumerateFiles(Paths.BaseDirectory, "static-set*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.StartsWith("static-set", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name["static-set".Length..], out var num))
            {
                sets.Add(num);
            }
        }

        return sets.Count > 0 ? sets.Max() : null;
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
