using System.Text.RegularExpressions;
using TftOverlay.Core.Models;

namespace TftOverlay.Core.Services;

public static partial class MetaClusteringService
{
    private const double SimilarityThreshold = 0.42;

    private static readonly HashSet<string> TankItemKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Warmogs", "DragonsClaw", "Bramble", "Gargoyle", "Redemption", "SpiritVisage",
        "Sunfire", "FrozenHeart", "ProtectorsVow", "Steadfast", "Evenshroud", "IonicSpark",
        "Crownguard", "AdaptiveHelm", "Aegis"
    };

    private static readonly HashSet<string> CarryItemKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "InfinityEdge", "Guinsoos", "LastWhisper", "GiantSlayer", "Bloodthirster",
        "Rabadons", "JeweledGauntlet", "SpearOfShojin", "BlueBuff", "Nashors",
        "HextechGunblade", "Archangels", "Deathblade", "RedBuff", "HandOfJustice",
        "TitansResolve", "SteraksGage", "EdgeOfNight", "Guardbreaker", "StrikersFlail",
        "Morellonomicon", "Runaans", "KrakensFury", "VoidStaff", "Quicksilver"
    };

    public static MetaSnapshot BuildMetaSnapshot(
        IReadOnlyList<MatchDto> matches,
        StaticCatalog catalog,
        string region,
        DateTimeOffset? latestMatchUtc = null)
    {
        var allBoards = matches
            .SelectMany(m => m.Info.Participants)
            .Where(p => p.Units.Count >= 4 && p.Placement is >= 1 and <= 8)
            .ToList();

        if (latestMatchUtc is null && matches.Count > 0)
        {
            var maxMs = matches.Max(m => m.Info.GameDatetime);
            if (maxMs > 0) latestMatchUtc = DateTimeOffset.FromUnixTimeMilliseconds(maxMs);
        }

        var freshnessSuffix = latestMatchUtc.HasValue
            ? $" • mới nhất {latestMatchUtc.Value.ToLocalTime():HH:mm dd/MM}"
            : string.Empty;

        if (allBoards.Count == 0)
        {
            return new MetaSnapshot
            {
                SetNumber = catalog.SetNumber,
                PatchVersion = catalog.PatchVersion,
                Region = region,
                SampleMatchCount = matches.Count,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                LatestMatchUtc = latestMatchUtc,
                Source = $"Riot API ({region}{freshnessSuffix})",
                Comps = []
            };
        }

        var champByApi = catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var traitByApi = catalog.Traits.ToDictionary(t => t.ApiName, t => t, StringComparer.OrdinalIgnoreCase);

        var itemLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in catalog.CompletedItems)
        {
            itemLookup[it.ApiName] = it.ApiName;
            var shortKey = StripItemPrefix(it.ApiName);
            itemLookup.TryAdd(shortKey, it.ApiName);
        }

        var clusters = new List<ClusterBucket>();

        foreach (var board in allBoards)
        {
            var vec = BuildBoardVector(board, champByApi);
            if (vec.Count == 0) continue;

            ClusterBucket? bestCluster = null;
            var bestSim = 0.0;

            foreach (var cluster in clusters)
            {
                var sim = WeightedJaccard(vec, cluster.Centroid);
                if (sim >= SimilarityThreshold && sim > bestSim)
                {
                    bestSim = sim;
                    bestCluster = cluster;
                }
            }

            if (bestCluster is null)
            {
                bestCluster = new ClusterBucket();
                clusters.Add(bestCluster);
            }

            bestCluster.Add(board, vec);
        }

        var minSamples = allBoards.Count < 40 ? 2 : Math.Max(3, allBoards.Count / 65);
        var comps = new List<MetaComp>();

        foreach (var cluster in clusters.Where(c => c.Boards.Count >= minSamples))
        {
            var comp = BuildCompFromCluster(cluster, allBoards.Count, catalog, champByApi, traitByApi, itemLookup, region);
            if (comp.Units.Count >= 4)
            {
                comps.Add(comp);
            }
        }

        comps = comps
            .OrderBy(c => TierRank(c.Tier))
            .ThenBy(c => c.AvgPlacement)
            .ThenByDescending(c => c.SampleCount)
            .Take(20)
            .ToList();

        return new MetaSnapshot
        {
            SetNumber = catalog.SetNumber,
            PatchVersion = catalog.PatchVersion,
            Region = region,
            SampleMatchCount = matches.Count,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            LatestMatchUtc = latestMatchUtc,
            Source = $"Riot API ({region} • {matches.Count} trận{freshnessSuffix})",
            Comps = comps
        };
    }

    private static string StripItemPrefix(string apiName)
    {
        if (apiName.StartsWith("TFT_Item_", StringComparison.OrdinalIgnoreCase))
        {
            return apiName["TFT_Item_".Length..];
        }
        if (apiName.StartsWith("DA_", StringComparison.OrdinalIgnoreCase))
        {
            return apiName["DA_".Length..];
        }
        return apiName;
    }

    private static string? ResolveItemApi(string rawItem, Dictionary<string, string> itemLookup)
    {
        if (string.IsNullOrWhiteSpace(rawItem)) return null;
        if (itemLookup.TryGetValue(rawItem, out var exact)) return exact;
        var stripped = StripItemPrefix(rawItem);
        return itemLookup.TryGetValue(stripped, out var mapped) ? mapped : null;
    }

    private static Dictionary<string, double> BuildBoardVector(
        ParticipantDto board,
        Dictionary<string, ChampionInfo> champByApi)
    {
        var vec = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in board.Units)
        {
            if (string.IsNullOrWhiteSpace(u.CharacterId)) continue;
            var cost = champByApi.TryGetValue(u.CharacterId, out var info) ? info.Cost : (u.Rarity + 1);
            var weight = (cost >= 4 || u.Tier >= 3) ? 2.0 : 1.0;
            var key = "U:" + u.CharacterId;
            if (!vec.TryGetValue(key, out var existing) || weight > existing)
            {
                vec[key] = weight;
            }
        }

        foreach (var tr in board.Traits.Where(t => t.TierCurrent > 0 && !string.IsNullOrWhiteSpace(t.Name)))
        {
            vec["T:" + tr.Name] = 0.5 * tr.TierCurrent;
        }

        return vec;
    }

    private static double WeightedJaccard(
        Dictionary<string, double> a,
        Dictionary<string, double> b)
    {
        double num = 0, den = 0;

        foreach (var (k, va) in a)
        {
            if (b.TryGetValue(k, out var vb))
            {
                num += Math.Min(va, vb);
                den += Math.Max(va, vb);
            }
            else
            {
                den += va;
            }
        }

        foreach (var (k, vb) in b)
        {
            if (!a.ContainsKey(k))
            {
                den += vb;
            }
        }

        return den <= 0 ? 0 : num / den;
    }

    private static MetaComp BuildCompFromCluster(
        ClusterBucket cluster,
        int totalBoards,
        StaticCatalog catalog,
        Dictionary<string, ChampionInfo> champByApi,
        Dictionary<string, TraitInfo> traitByApi,
        Dictionary<string, string> itemLookup,
        string region)
    {
        var count = cluster.Boards.Count;
        var avgPlace = Math.Round(cluster.Boards.Average(b => b.Placement), 2);
        var top4Rate = Math.Round(cluster.Boards.Count(b => b.Placement <= 4) * 100.0 / count, 1);
        var winRate = Math.Round(cluster.Boards.Count(b => b.Placement == 1) * 100.0 / count, 1);
        var pickRate = Math.Round(count * 100.0 / totalBoards, 1);
        var avgLevel = cluster.Boards.Average(b => b.Level);

        var tier = avgPlace switch
        {
            <= 4.15 => "S",
            <= 4.40 => "A",
            <= 4.65 => "B",
            _ => "C"
        };

        // Aggregate units
        var unitStats = new Dictionary<string, UnitAgg>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in cluster.Boards)
        {
            var seenOnBoard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in b.Units)
            {
                if (string.IsNullOrWhiteSpace(u.CharacterId)) continue;
                if (!unitStats.TryGetValue(u.CharacterId, out var agg))
                {
                    agg = new UnitAgg(u.CharacterId);
                    unitStats[u.CharacterId] = agg;
                }

                if (seenOnBoard.Add(u.CharacterId)) agg.Appearances++;
                if (u.Tier >= 3) agg.ThreeStarCount++;
                agg.TotalItems += u.ItemNames.Count;

                foreach (var it in u.ItemNames)
                {
                    var resolved = ResolveItemApi(it, itemLookup);
                    if (resolved != null)
                    {
                        agg.ItemCounts[resolved] = agg.ItemCounts.GetValueOrDefault(resolved) + 1;
                    }
                }
            }
        }

        var targetUnitCount = avgLevel >= 8.7 ? 9 : 8;
        var chosenAggs = unitStats.Values
            .OrderByDescending(u => u.Appearances)
            .ThenByDescending(u => u.TotalItems)
            .Where(u => u.Appearances >= count * 0.25)
            .Take(targetUnitCount)
            .ToList();

        if (chosenAggs.Count < 6)
        {
            chosenAggs = unitStats.Values
                .OrderByDescending(u => u.Appearances)
                .ThenByDescending(u => u.TotalItems)
                .Take(Math.Min(targetUnitCount, unitStats.Count))
                .ToList();
        }

        var scoredForCarry = chosenAggs
            .Select(u =>
            {
                var cost = champByApi.TryGetValue(u.ApiName, out var info) ? info.Cost : 3;
                var avgItems = (double)u.TotalItems / Math.Max(1, u.Appearances);
                var threeStarRate = (double)u.ThreeStarCount / Math.Max(1, u.Appearances);
                var tankBias = u.ItemCounts.Keys.Count(IsTankItem) > u.ItemCounts.Keys.Count(IsCarryItem) ? -1.2 : 0.0;
                var score = avgItems * 2.2 + (cost >= 4 ? 1.4 : 0) + threeStarRate * 2.0 + tankBias;
                return (Agg: u, Score: score);
            })
            .OrderByDescending(x => x.Score)
            .ToList();

        var mainCarry = scoredForCarry.FirstOrDefault().Agg;
        var mainTank = chosenAggs
            .Where(u => !string.Equals(u.ApiName, mainCarry?.ApiName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(u => u.ItemCounts.Where(kv => IsTankItem(kv.Key)).Sum(kv => kv.Value))
            .ThenByDescending(u => u.Appearances)
            .FirstOrDefault();

        var compUnits = chosenAggs.Select(agg =>
        {
            var cost = champByApi.TryGetValue(agg.ApiName, out var info) ? info.Cost : 3;
            var threeStarRate = (double)agg.ThreeStarCount / Math.Max(1, agg.Appearances);
            var isCarry = string.Equals(agg.ApiName, mainCarry?.ApiName, StringComparison.OrdinalIgnoreCase);
            var isTank = string.Equals(agg.ApiName, mainTank?.ApiName, StringComparison.OrdinalIgnoreCase) && !isCarry;

            var topItems = agg.ItemCounts
                .OrderByDescending(kv => kv.Value)
                .Take(3)
                .Select(kv => kv.Key)
                .ToList();

            return new CompUnit
            {
                ChampionApiName = agg.ApiName,
                TargetStars = (cost <= 3 && threeStarRate >= 0.45) ? 3 : 2,
                IsCarry = isCarry,
                IsTank = isTank,
                RecommendedItems = topItems
            };
        }).ToList();

        AssignDefaultHexPositions(compUnits, champByApi);

        var activeTraits = ComputeActiveTraits(compUnits, catalog);
        if (activeTraits.Count == 0)
        {
            activeTraits = AggregateTraitsFromBoards(cluster.Boards, traitByApi);
        }

        var carryCost = mainCarry != null && champByApi.TryGetValue(mainCarry.ApiName, out var cInfo) ? cInfo.Cost : 4;
        var carryStars = compUnits.FirstOrDefault(u => u.IsCarry)?.TargetStars ?? 2;
        var playstyle = (carryCost <= 3 && carryStars == 3) ? "Reroll"
            : (avgLevel >= 8.65 ? "Fast 9" : "Fast 8");

        var levelingGuide = playstyle switch
        {
            "Reroll" => carryCost <= 1
                ? "Slow roll tại cấp 5 (3-1/3-2) để lên 3★ chủ lực, sau đó lên 7-8 hoàn thiện khung."
                : carryCost == 2
                    ? "Lên cấp 6 ở 3-2, slow roll trên 50 vàng kiếm 3★ rồi đẩy cấp 8."
                    : "Lên cấp 7 ở 4-1, slow roll kiếm 3★ tướng 3 vàng rồi lên 8.",
            "Fast 9" => "Giữ máu đầu trận, lên 8 ở 4-2 ổn định khung tạm, tích tiền lên 9 ở 5-2 tìm tướng 5 vàng.",
            _ => "2-1 lên 4, 2-5 lên 5, 3-2 lên 6, 4-2 lên 8 roll mạnh tìm chủ lực 4 vàng 2★."
        };

        var carryDisplayName = mainCarry != null && champByApi.TryGetValue(mainCarry.ApiName, out var carryInfo)
            ? carryInfo.Name
            : (mainCarry?.ApiName ?? "Flex");

        // Prefer multi-unit synergy trait over 1-unit unique trait for readable comp title
        var topTraitName = activeTraits.FirstOrDefault(t => t.Count >= 2 && t.ActiveMinUnits >= 2)?.TraitName
            ?? activeTraits.FirstOrDefault(t => t.ActiveMinUnits >= 2)?.TraitName
            ?? activeTraits.FirstOrDefault()?.TraitName
            ?? string.Empty;

        var compName = playstyle == "Reroll"
            ? $"{carryDisplayName} Reroll"
            : string.IsNullOrWhiteSpace(topTraitName) ? carryDisplayName : $"{topTraitName} {carryDisplayName}";

        return new MetaComp
        {
            Id = $"riot-{catalog.SetNumber}-{Math.Abs(compName.GetHashCode()):x6}",
            Name = compName,
            Tier = tier,
            Playstyle = playstyle,
            AvgPlacement = avgPlace,
            Top4Rate = top4Rate,
            WinRate = winRate,
            PickRate = pickRate,
            SampleCount = count,
            Units = compUnits,
            ActiveTraits = activeTraits,
            LevelingGuide = levelingGuide,
            TeamPlannerCode = TeamPlannerCodeService.Encode(compUnits, catalog),
            Notes = $"Tổng hợp từ {count} lượt chơi bậc Cao/Thách Đấu ({region}).",
            IsCustom = false,
            IsPinned = false
        };
    }

    private static List<CompTraitSummary> AggregateTraitsFromBoards(
        List<ParticipantDto> boards,
        Dictionary<string, TraitInfo> traitByApi)
    {
        var agg = new Dictionary<string, (int Appearances, int TotalUnits, int MaxTier, int MaxStyle)>(StringComparer.OrdinalIgnoreCase);

        foreach (var b in boards)
        {
            foreach (var tr in b.Traits.Where(t => t.TierCurrent > 0 && !string.IsNullOrWhiteSpace(t.Name)))
            {
                var cur = agg.GetValueOrDefault(tr.Name);
                agg[tr.Name] = (
                    cur.Appearances + 1,
                    cur.TotalUnits + tr.NumUnits,
                    Math.Max(cur.MaxTier, tr.TierCurrent),
                    Math.Max(cur.MaxStyle, tr.Style));
            }
        }

        var minApps = Math.Max(1, boards.Count * 0.40);
        return agg
            .Where(kv => kv.Value.Appearances >= minApps)
            .Select(kv =>
            {
                var avgUnits = Math.Max(1, (int)Math.Round((double)kv.Value.TotalUnits / kv.Value.Appearances));
                var displayName = traitByApi.TryGetValue(kv.Key, out var info)
                    ? info.Name
                    : CleanFallbackTraitName(kv.Key);
                return new CompTraitSummary
                {
                    TraitName = displayName,
                    Count = avgUnits,
                    ActiveMinUnits = avgUnits,
                    Style = kv.Value.MaxStyle > 0 ? kv.Value.MaxStyle : kv.Value.MaxTier
                };
            })
            .OrderByDescending(s => s.Count >= 2)
            .ThenByDescending(s => s.Count)
            .ThenByDescending(s => s.Style)
            .Take(7)
            .ToList();
    }

    private static string CleanFallbackTraitName(string apiName)
    {
        var s = apiName;
        if (s.StartsWith("DA_", StringComparison.OrdinalIgnoreCase)) s = s[3..];
        s = TraitSuffixRegex().Replace(s, "");
        return s.Replace('_', ' ').Trim();
    }

    public static List<CompTraitSummary> ComputeActiveTraits(
        IEnumerable<CompUnit> units,
        StaticCatalog catalog)
    {
        var champByApi = catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var traitByName = catalog.Traits
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var api in units.Select(u => u.ChampionApiName).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!champByApi.TryGetValue(api, out var champ)) continue;
            foreach (var tr in champ.Traits)
            {
                counts[tr] = counts.GetValueOrDefault(tr) + 1;
            }
        }

        var summaries = new List<CompTraitSummary>();
        foreach (var (traitName, count) in counts)
        {
            var activeMin = 0;
            var style = 0;
            if (traitByName.TryGetValue(traitName, out var info))
            {
                var reached = info.Breakpoints.Where(b => count >= b.MinUnits).OrderByDescending(b => b.MinUnits).FirstOrDefault();
                if (reached != null)
                {
                    activeMin = reached.MinUnits;
                    style = reached.Style;
                }
            }

            if (activeMin > 0 || count >= 2)
            {
                summaries.Add(new CompTraitSummary
                {
                    TraitName = traitName,
                    Count = count,
                    ActiveMinUnits = activeMin,
                    Style = style
                });
            }
        }

        return summaries
            .OrderByDescending(s => s.ActiveMinUnits > 0)
            .ThenByDescending(s => s.Style)
            .ThenByDescending(s => s.Count)
            .ToList();
    }

    public static void AssignDefaultHexPositions(
        List<CompUnit> units,
        Dictionary<string, ChampionInfo> champByApi)
    {
        var occupied = new HashSet<(int Row, int Col)>();
        int[] frontCols = [3, 2, 4, 1, 5, 0, 6];
        int[] backCols = [0, 6, 1, 5, 2, 4, 3];

        bool TryPlace(CompUnit u, int[] preferredRows, int[] preferredCols)
        {
            foreach (var r in preferredRows)
            {
                foreach (var c in preferredCols)
                {
                    if (occupied.Add((r, c)))
                    {
                        u.Row = r;
                        u.Col = c;
                        return true;
                    }
                }
            }
            return false;
        }

        var ordered = units
            .OrderByDescending(u => u.IsTank)
            .ThenByDescending(u => u.IsCarry)
            .ThenByDescending(u => champByApi.TryGetValue(u.ChampionApiName, out var info) ? info.Cost : 1)
            .ToList();

        foreach (var u in ordered)
        {
            var hasTankItem = u.RecommendedItems.Any(IsTankItem);
            var hasCarryItem = u.RecommendedItems.Any(IsCarryItem);

            if (u.IsTank || (hasTankItem && !u.IsCarry))
            {
                TryPlace(u, [0, 1, 2, 3], frontCols);
            }
            else if (u.IsCarry || hasCarryItem)
            {
                TryPlace(u, [3, 2, 1, 0], backCols);
            }
            else
            {
                TryPlace(u, [1, 2, 0, 3], frontCols);
            }
        }
    }

    private static bool IsTankItem(string apiName) =>
        TankItemKeywords.Any(k => apiName.Contains(k, StringComparison.OrdinalIgnoreCase));

    private static bool IsCarryItem(string apiName) =>
        CarryItemKeywords.Any(k => apiName.Contains(k, StringComparison.OrdinalIgnoreCase));

    private static int TierRank(string tier) => tier switch
    {
        "S" => 0,
        "A" => 1,
        "B" => 2,
        _ => 3
    };

    private sealed class ClusterBucket
    {
        public List<ParticipantDto> Boards { get; } = [];
        public Dictionary<string, double> Centroid { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void Add(ParticipantDto board, Dictionary<string, double> vec)
        {
            var prevCount = Boards.Count;
            Boards.Add(board);
            var newCount = Boards.Count;

            var allKeys = Centroid.Keys.Union(vec.Keys, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var k in allKeys)
            {
                var cVal = Centroid.GetValueOrDefault(k);
                var vVal = vec.GetValueOrDefault(k);
                Centroid[k] = ((cVal * prevCount) + vVal) / newCount;
            }
        }
    }

    private sealed class UnitAgg
    {
        public string ApiName { get; }
        public int Appearances { get; set; }
        public int ThreeStarCount { get; set; }
        public int TotalItems { get; set; }
        public Dictionary<string, int> ItemCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public UnitAgg(string apiName) => ApiName = apiName;
    }

    [GeneratedRegex(@"(\d+|_UniqueTrait)$", RegexOptions.IgnoreCase)]
    private static partial Regex TraitSuffixRegex();
}
