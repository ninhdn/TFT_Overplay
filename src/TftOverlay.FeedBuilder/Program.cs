using TftOverlay.Core.Models;
using TftOverlay.Core.Services;
using TftOverlay.Core.Storage;

var outputPath = Path.Combine("data", "meta-latest.json");
var regionsCsv = Environment.GetEnvironmentVariable("FEED_REGIONS") ?? "VN2,KR";
var matchesStr = Environment.GetEnvironmentVariable("FEED_MATCHES_PER_REGION") ?? "60";
var matchesPerRegion = int.TryParse(matchesStr, out var parsedM) ? Math.Clamp(parsedM, 10, 200) : 60;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--help":
        case "-h":
            Console.WriteLine("TftOverlay.FeedBuilder — Build static Meta Feed JSON from live Riot API");
            Console.WriteLine("Options:");
            Console.WriteLine("  --output <path>     Output JSON file path (default: data/meta-latest.json)");
            Console.WriteLine("  --regions <csv>     Comma-separated Riot regions (default: VN2,KR)");
            Console.WriteLine("  --matches <int>     Ranked matches per region, 10..200 (default: 60)");
            Console.WriteLine("Environment:");
            Console.WriteLine("  RIOT_API_KEY        Required Riot Games API key");
            return 0;
        case "--output" when i + 1 < args.Length:
            outputPath = args[++i];
            break;
        case "--regions" when i + 1 < args.Length:
            regionsCsv = args[++i];
            break;
        case "--matches" when i + 1 < args.Length && int.TryParse(args[i + 1], out var m):
            matchesPerRegion = Math.Clamp(m, 10, 200);
            i++;
            break;
    }
}

var apiKey = Environment.GetEnvironmentVariable("RIOT_API_KEY")?.Trim();
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("ERROR: RIOT_API_KEY environment variable is not set.");
    return 1;
}

var regions = regionsCsv
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(r => r.ToUpperInvariant())
    .Distinct()
    .Where(r => AppSettings.SupportedRegions.Contains(r))
    .ToList();

if (regions.Count == 0)
{
    regions = ["VN2"];
}

var tempWorkDir = Path.Combine(Path.GetTempPath(), $"tft-feedbuilder-{Guid.NewGuid():N}");
try
{
    var paths = new AppPaths(tempWorkDir);
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
    var sync = new CDragonSyncService(http, paths);
    var riot = new RiotApiClient(http, new RiotRateLimiter());
    var crawler = new MetaCrawlerService(riot, paths);

    Console.WriteLine("Syncing latest live static catalog (DataDragon)...");
    var catalog = await sync.SyncAsync();
    Console.WriteLine($"Catalog synced: Set {catalog.SetNumber}, Patch {catalog.PatchVersion}, {catalog.Champions.Count} champs.");

    var allMatches = new List<MatchDto>();
    var succeededRegions = new List<string>();

    foreach (var region in regions)
    {
        try
        {
            Console.WriteLine($"Crawling up to {matchesPerRegion} ranked matches from {region}...");
            var raw = await crawler.CrawlRankedMatchesAsync(region, apiKey, catalog.SetNumber, matchesPerRegion);
            Console.WriteLine($"  {region}: fetched {raw.Matches.Count} ranked matches (detected Set {raw.DetectedSetNumber}).");
            allMatches.AddRange(raw.Matches);
            if (raw.Matches.Count > 0) succeededRegions.Add(region);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"WARN: Failed to crawl {region}: {ex.Message}");
        }
    }

    if (allMatches.Count == 0)
    {
        Console.Error.WriteLine("ERROR: No ranked matches collected from any region.");
        return 2;
    }

    var latestSet = allMatches.Max(m => m.Info.TftSetNumber);
    var dedupedMatches = allMatches
        .Where(m => m.Info.TftSetNumber == latestSet)
        .GroupBy(m => string.IsNullOrWhiteSpace(m.Metadata.MatchId) ? Guid.NewGuid().ToString("N") : m.Metadata.MatchId, StringComparer.OrdinalIgnoreCase)
        .Select(g => g.First())
        .OrderByDescending(m => m.Info.GameDatetime)
        .ToList();

    if (latestSet > 0 && latestSet != catalog.SetNumber)
    {
        Console.WriteLine($"Detected newer Set {latestSet} in live matches — refreshing static catalog...");
        catalog = await sync.SyncAsync(latestSet);
    }

    var latestMs = dedupedMatches.Max(m => m.Info.GameDatetime);
    DateTimeOffset? latestUtc = latestMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(latestMs) : null;
    var regionLabel = string.Join("+", succeededRegions.Count > 0 ? succeededRegions : regions);

    var snapshot = MetaClusteringService.BuildMetaSnapshot(dedupedMatches, catalog, regionLabel, latestUtc);
    if (snapshot.Comps.Count == 0)
    {
        Console.Error.WriteLine("ERROR: Clustering produced 0 meta comps.");
        return 3;
    }

    await JsonFileStore.SaveAtomicAsync(outputPath, snapshot);
    Console.WriteLine($"Feed written to {outputPath}: Set {snapshot.SetNumber}, Patch {snapshot.PatchVersion}, {snapshot.Comps.Count} comps from {dedupedMatches.Count} matches ({regionLabel}).");
    return 0;
}
finally
{
    try
    {
        if (Directory.Exists(tempWorkDir)) Directory.Delete(tempWorkDir, recursive: true);
    }
    catch
    {
        // Ignore temp cleanup failure
    }
}
