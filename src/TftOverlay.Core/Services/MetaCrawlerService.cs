using System.Collections.Concurrent;
using TftOverlay.Core.Models;
using TftOverlay.Core.Storage;

namespace TftOverlay.Core.Services;

public sealed record RawCrawlResult(
    int DetectedSetNumber,
    DateTimeOffset? LatestMatchUtc,
    List<MatchDto> Matches);

public sealed class MetaCrawlerService
{
    private const int RankedTftQueueId = 1100;

    private readonly RiotApiClient _riot;
    private readonly AppPaths _paths;

    public MetaCrawlerService(RiotApiClient riot, AppPaths paths)
    {
        _riot = riot;
        _paths = paths;
    }

    public async Task<RawCrawlResult> CrawlRankedMatchesAsync(
        string region,
        string apiKey,
        int preferredSetNumber = 0,
        int targetMatchCount = 45,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        targetMatchCount = Math.Clamp(targetMatchCount, 10, 200);
        _paths.EnsureDirectories();

        progress?.Report(new SyncProgress("League", 5, $"Đang lấy bảng xếp hạng Thách Đấu ({region})..."));
        var entries = new List<LeagueEntryDto>();

        var challenger = await _riot.GetChallengerLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
        entries.AddRange(challenger.Entries);

        if (entries.Count < 15)
        {
            progress?.Report(new SyncProgress("League", 10, "Bổ sung người chơi Đại Cao Thủ..."));
            var gm = await _riot.GetGrandmasterLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
            entries.AddRange(gm.Entries);
        }

        if (entries.Count < 15)
        {
            progress?.Report(new SyncProgress("League", 14, "Bổ sung người chơi Cao Thủ..."));
            var master = await _riot.GetMasterLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
            entries.AddRange(master.Entries);
        }

        if (entries.Count < 10)
        {
            progress?.Report(new SyncProgress("League", 18, "Bổ sung người chơi Kim Cương I..."));
            try
            {
                var diamond = await _riot.GetLeagueEntriesByTierAsync(region, "DIAMOND", "I", apiKey, ct).ConfigureAwait(false);
                entries.AddRange(diamond);
            }
            catch (RiotApiException ex) when (ex.Kind == RiotApiErrorKind.NotFound)
            {
                // Ignore if division endpoint has no entries
            }
        }

        var topPlayers = entries
            .OrderByDescending(e => e.LeaguePoints)
            .Take(25)
            .ToList();

        if (topPlayers.Count == 0)
        {
            throw new InvalidOperationException($"Không tìm thấy người chơi xếp hạng nào ở khu vực {region}.");
        }

        progress?.Report(new SyncProgress("MatchIds", 22, $"Đang lấy danh sách {targetMatchCount} trận mới nhất từ {region}..."));
        var uniqueMatchIds = new List<string>();
        var seenMatchIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var player in topPlayers)
        {
            ct.ThrowIfCancellationRequested();
            if (uniqueMatchIds.Count >= targetMatchCount) break;

            var puuid = player.Puuid;
            if (string.IsNullOrWhiteSpace(puuid) && !string.IsNullOrWhiteSpace(player.SummonerId))
            {
                var summoner = await _riot.GetSummonerByIdAsync(region, player.SummonerId, apiKey, ct).ConfigureAwait(false);
                puuid = summoner.Puuid;
            }

            if (string.IsNullOrWhiteSpace(puuid)) continue;

            var matchIds = await _riot.GetMatchIdsByPuuidAsync(region, puuid, 15, apiKey, ct).ConfigureAwait(false);
            foreach (var mid in matchIds)
            {
                if (seenMatchIds.Add(mid))
                {
                    uniqueMatchIds.Add(mid);
                    if (uniqueMatchIds.Count >= targetMatchCount) break;
                }
            }
        }

        if (uniqueMatchIds.Count == 0)
        {
            throw new InvalidOperationException($"Không lấy được mã trận đấu nào từ người chơi rank cao ở {region}.");
        }

        var fetchedMatches = new ConcurrentBag<MatchDto>();
        using var gate = new SemaphoreSlim(5);
        var completed = 0;
        var total = uniqueMatchIds.Count;

        var fetchTasks = uniqueMatchIds.Select(async mid =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var cached = await TryLoadCachedMatchAsync(region, preferredSetNumber, mid, ct).ConfigureAwait(false);
                if (cached == null)
                {
                    try
                    {
                        cached = await _riot.GetMatchAsync(region, mid, apiKey, ct).ConfigureAwait(false);
                        if (cached.Info.TftSetNumber > 0)
                        {
                            var savePath = _paths.GetMatchCachePath(region, cached.Info.TftSetNumber, mid);
                            await JsonFileStore.SaveAtomicAsync(savePath, cached, ct).ConfigureAwait(false);
                        }
                    }
                    catch (RiotApiException ex) when (ex.Kind == RiotApiErrorKind.NotFound)
                    {
                        cached = null;
                    }
                }

                if (cached != null && cached.Info.QueueId == RankedTftQueueId && cached.Info.TftSetNumber > 0)
                {
                    fetchedMatches.Add(cached);
                }
            }
            finally
            {
                gate.Release();
                var done = Interlocked.Increment(ref completed);
                if (done % 5 == 0 || done == total)
                {
                    var pct = 25 + (int)(done * 65.0 / total);
                    progress?.Report(new SyncProgress("Matches", pct, $"Đã tải {done}/{total} trận ({region})..."));
                }
            }
        });

        await Task.WhenAll(fetchTasks).ConfigureAwait(false);

        var rankedList = fetchedMatches.ToList();
        if (rankedList.Count == 0)
        {
            return new RawCrawlResult(preferredSetNumber, null, []);
        }

        // Auto-detect the latest active set from live matches so Set updates immediately when Riot launches a new Set
        var detectedSet = rankedList.Max(m => m.Info.TftSetNumber);
        var filtered = rankedList
            .Where(m => m.Info.TftSetNumber == detectedSet)
            .OrderByDescending(m => m.Info.GameDatetime)
            .ToList();

        var latestMs = filtered.Max(m => m.Info.GameDatetime);
        DateTimeOffset? latestUtc = latestMs > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(latestMs)
            : null;

        return new RawCrawlResult(detectedSet, latestUtc, filtered);
    }

    public async Task<MetaSnapshot> CrawlAndBuildMetaAsync(
        string region,
        string apiKey,
        StaticCatalog catalog,
        int targetMatchCount = 45,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        var raw = await CrawlRankedMatchesAsync(region, apiKey, catalog.SetNumber, targetMatchCount, progress, ct)
            .ConfigureAwait(false);

        progress?.Report(new SyncProgress("Cluster", 94, $"Đang phân tích & gom cụm {raw.Matches.Count} trận Ranked Set {raw.DetectedSetNumber}..."));
        var snapshot = MetaClusteringService.BuildMetaSnapshot(raw.Matches, catalog, region, raw.LatestMatchUtc);
        await JsonFileStore.SaveAtomicAsync(_paths.GetMetaSnapshotPath(catalog.SetNumber), snapshot, ct)
            .ConfigureAwait(false);

        progress?.Report(new SyncProgress("Done", 100, $"Hoàn tất: {snapshot.Comps.Count} đội hình Meta từ {raw.Matches.Count} trận mới nhất."));
        return snapshot;
    }

    private async Task<MatchDto?> TryLoadCachedMatchAsync(
        string region,
        int preferredSetNumber,
        string matchId,
        CancellationToken ct)
    {
        if (preferredSetNumber > 0)
        {
            var directPath = _paths.GetMatchCachePath(region, preferredSetNumber, matchId);
            if (File.Exists(directPath))
            {
                return await JsonFileStore.LoadOrDefaultAsync<MatchDto?>(directPath, static () => null, ct)
                    .ConfigureAwait(false);
            }
        }

        var safeRegion = string.Concat(region.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        var regionDir = Path.Combine(_paths.MatchCacheDirectory, safeRegion);
        if (!Directory.Exists(regionDir)) return null;

        var safeMatchId = string.Concat(matchId.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'));
        foreach (var file in Directory.EnumerateFiles(regionDir, $"*-{safeMatchId}.json"))
        {
            return await JsonFileStore.LoadOrDefaultAsync<MatchDto?>(file, static () => null, ct)
                .ConfigureAwait(false);
        }

        return null;
    }
}
