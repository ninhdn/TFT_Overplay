using TftOverlay.Core.Models;
using TftOverlay.Core.Storage;

namespace TftOverlay.Core.Services;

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

    public async Task<MetaSnapshot> CrawlAndBuildMetaAsync(
        string region,
        string apiKey,
        StaticCatalog catalog,
        int targetMatchCount = 120,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        targetMatchCount = Math.Clamp(targetMatchCount, 10, 300);
        _paths.EnsureDirectories();

        progress?.Report(new SyncProgress("League", 5, $"Đang lấy bảng xếp hạng Thách Đấu ({region})..."));
        var entries = new List<LeagueEntryDto>();

        var challenger = await _riot.GetChallengerLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
        entries.AddRange(challenger.Entries);

        if (entries.Count < 25)
        {
            progress?.Report(new SyncProgress("League", 10, "Bổ sung thêm người chơi Đại Cao Thủ..."));
            var gm = await _riot.GetGrandmasterLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
            entries.AddRange(gm.Entries);
        }

        if (entries.Count < 25)
        {
            progress?.Report(new SyncProgress("League", 12, "Bổ sung thêm người chơi Cao Thủ..."));
            var master = await _riot.GetMasterLeagueAsync(region, apiKey, ct).ConfigureAwait(false);
            entries.AddRange(master.Entries);
        }

        var topPlayers = entries
            .OrderByDescending(e => e.LeaguePoints)
            .Take(40)
            .ToList();

        if (topPlayers.Count == 0)
        {
            throw new InvalidOperationException($"Không tìm thấy người chơi xếp hạng nào ở khu vực {region}.");
        }

        progress?.Report(new SyncProgress("MatchIds", 18, $"Đang thu thập danh sách trận đấu từ {topPlayers.Count} cao thủ..."));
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

            var matchIds = await _riot.GetMatchIdsByPuuidAsync(region, puuid, 12, apiKey, ct).ConfigureAwait(false);
            foreach (var mid in matchIds)
            {
                if (seenMatchIds.Add(mid))
                {
                    uniqueMatchIds.Add(mid);
                    if (uniqueMatchIds.Count >= targetMatchCount) break;
                }
            }
        }

        var matches = new List<MatchDto>();
        for (var i = 0; i < uniqueMatchIds.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var mid = uniqueMatchIds[i];

            var cachePath = _paths.GetMatchCachePath(region, catalog.SetNumber, mid);
            MatchDto? match = null;
            if (File.Exists(cachePath))
            {
                match = await JsonFileStore.LoadOrDefaultAsync<MatchDto?>(cachePath, static () => null, ct)
                    .ConfigureAwait(false);
            }

            if (match is null)
            {
                try
                {
                    match = await _riot.GetMatchAsync(region, mid, apiKey, ct).ConfigureAwait(false);
                    if (match.Info.TftSetNumber == catalog.SetNumber || match.Info.TftSetNumber > 0)
                    {
                        var savePath = _paths.GetMatchCachePath(region, match.Info.TftSetNumber, mid);
                        await JsonFileStore.SaveAtomicAsync(savePath, match, ct).ConfigureAwait(false);
                    }
                }
                catch (RiotApiException ex) when (ex.Kind == RiotApiErrorKind.NotFound)
                {
                    continue;
                }
            }

            if (match.Info.QueueId == RankedTftQueueId && match.Info.TftSetNumber == catalog.SetNumber)
            {
                matches.Add(match);
            }

            if ((i + 1) % 5 == 0 || i == uniqueMatchIds.Count - 1)
            {
                var pct = 20 + (int)((i + 1) * 70.0 / uniqueMatchIds.Count);
                progress?.Report(new SyncProgress("Matches", pct, $"Đã tải {i + 1}/{uniqueMatchIds.Count} trận (hợp lệ Set {catalog.SetNumber}: {matches.Count})..."));
            }
        }

        progress?.Report(new SyncProgress("Cluster", 94, $"Đang phân tích & gom cụm {matches.Count} trận Ranked..."));
        var snapshot = MetaClusteringService.BuildMetaSnapshot(matches, catalog, region);
        await JsonFileStore.SaveAtomicAsync(_paths.GetMetaSnapshotPath(catalog.SetNumber), snapshot, ct)
            .ConfigureAwait(false);

        progress?.Report(new SyncProgress("Done", 100, $"Hoàn tất: tạo {snapshot.Comps.Count} đội hình Meta từ {matches.Count} trận."));
        return snapshot;
    }
}
