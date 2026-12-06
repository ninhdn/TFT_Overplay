using TftOverlay.Core.Models;

namespace TftOverlay.Core.Services;

public static class StarterMetaGenerator
{
    public static MetaSnapshot Generate(StaticCatalog catalog)
    {
        if (catalog.Champions.Count == 0)
        {
            return new MetaSnapshot
            {
                SetNumber = catalog.SetNumber,
                PatchVersion = catalog.PatchVersion,
                Region = "Starter",
                SampleMatchCount = 0,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Source = "Starter (Chưa có dữ liệu tướng)",
                Comps = []
            };
        }

        var champByApi = catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);

        // Pick non-emblem completed items for carry / tank assignment
        var adItems = PickMatchingItems(catalog.CompletedItems, ["InfinityEdge", "Guinsoos", "LastWhisper", "GiantSlayer", "Bloodthirster", "SteraksGage", "Deathblade", "RedBuff"]);
        var apItems = PickMatchingItems(catalog.CompletedItems, ["SpearOfShojin", "JeweledGauntlet", "Rabadons", "BlueBuff", "Archangels", "Nashors", "HextechGunblade", "Morellonomicon"]);
        var tankItems = PickMatchingItems(catalog.CompletedItems, ["Warmogs", "Gargoyle", "DragonsClaw", "Bramble", "Redemption", "Sunfire", "Steadfast", "FrozenHeart"]);

        // Group champions by trait
        var traitGroups = catalog.Champions
            .SelectMany(c => c.Traits.Select(t => (Trait: t, Champ: c)))
            .GroupBy(x => x.Trait, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Trait = g.Key,
                Champs = g.Select(x => x.Champ).DistinctBy(c => c.ApiName).OrderByDescending(c => c.Cost).ToList()
            })
            .Where(g => g.Champs.Count >= 4)
            .OrderByDescending(g => g.Champs.Count)
            .ThenByDescending(g => g.Champs.Max(c => c.Cost))
            .Take(9)
            .ToList();

        // Fallback when static source (e.g., DataDragon live patch) has champions without per-unit traits
        if (traitGroups.Count == 0)
        {
            var highCost = catalog.Champions.Where(c => c.Cost >= 4).ToList();
            var midCost = catalog.Champions.Where(c => c.Cost is 2 or 3).ToList();
            var lowCost = catalog.Champions.Where(c => c.Cost <= 2).ToList();

            var pool = catalog.Champions.OrderByDescending(c => c.Cost).ToList();
            var bucketCount = Math.Min(5, Math.Max(1, pool.Count / 6));
            for (var b = 0; b < bucketCount; b++)
            {
                var chunk = new List<ChampionInfo>();
                if (highCost.Count > b) chunk.Add(highCost[b]);
                if (highCost.Count > b + 3) chunk.Add(highCost[b + 3]);
                chunk.AddRange(midCost.Skip(b * 3).Take(4));
                chunk.AddRange(lowCost.Skip(b * 2).Take(3));
                foreach (var extra in pool)
                {
                    if (chunk.Count >= 8) break;
                    if (!chunk.Any(x => x.ApiName.Equals(extra.ApiName, StringComparison.OrdinalIgnoreCase)))
                    {
                        chunk.Add(extra);
                    }
                }

                if (chunk.Count >= 4)
                {
                    traitGroups.Add(new { Trait = "Meta", Champs = chunk.DistinctBy(c => c.ApiName).ToList() });
                }
            }
        }

        var comps = new List<MetaComp>();
        string[] tiers = ["S", "S", "A", "A", "A", "B", "B", "B", "C"];
        double[] avgPlaces = [3.82, 3.98, 4.18, 4.24, 4.35, 4.46, 4.52, 4.61, 4.72];

        for (var i = 0; i < traitGroups.Count; i++)
        {
            var group = traitGroups[i];
            var selected = new List<ChampionInfo>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in group.Champs.Take(6))
            {
                if (used.Add(c.ApiName)) selected.Add(c);
            }

            // Fill up to 8 champions by picking synergistic partners sharing secondary traits
            var secondaryTraits = selected
                .SelectMany(c => c.Traits)
                .Where(t => !t.Equals(group.Trait, StringComparison.OrdinalIgnoreCase))
                .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .ToList();

            foreach (var secTrait in secondaryTraits)
            {
                if (selected.Count >= 8) break;
                foreach (var candidate in catalog.Champions
                    .Where(c => c.Traits.Contains(secTrait, StringComparer.OrdinalIgnoreCase))
                    .OrderByDescending(c => c.Cost))
                {
                    if (used.Add(candidate.ApiName))
                    {
                        selected.Add(candidate);
                        if (selected.Count >= 8) break;
                    }
                }
            }

            // Fill remaining slots with high-value flex units if still < 8
            if (selected.Count < 8)
            {
                foreach (var c in catalog.Champions.OrderByDescending(c => c.Cost))
                {
                    if (used.Add(c.ApiName))
                    {
                        selected.Add(c);
                        if (selected.Count >= 8) break;
                    }
                }
            }

            // Vary playstyle: 2 reroll comps + 1 fast 9 + rest fast 8
            var isReroll = i is 2 or 6 && selected.Any(c => c.Cost is 2 or 3);
            var isFast9 = i == 1 && selected.Any(c => c.Cost >= 5);
            var playstyle = isReroll ? "Reroll" : (isFast9 ? "Fast 9" : "Fast 8");

            var mainCarry = isReroll
                ? selected.Where(c => c.Cost is 2 or 3).OrderByDescending(c => c.Cost).First()
                : selected.OrderByDescending(c => c.Cost).First();

            var mainTank = selected
                .Where(c => !c.ApiName.Equals(mainCarry.ApiName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(c => c.Cost is 3 or 4 ? 10 : c.Cost)
                .FirstOrDefault() ?? selected.Last();

            var useAp = i % 2 == 1;
            var carryKit = (useAp ? apItems : adItems).Take(3).ToList();
            var tankKit = tankItems.Take(3).ToList();

            var compUnits = selected.Select(c =>
            {
                var isCarry = c.ApiName.Equals(mainCarry.ApiName, StringComparison.OrdinalIgnoreCase);
                var isTank = c.ApiName.Equals(mainTank.ApiName, StringComparison.OrdinalIgnoreCase) && !isCarry;
                return new CompUnit
                {
                    ChampionApiName = c.ApiName,
                    TargetStars = (isReroll && c.Cost <= 3) ? 3 : 2,
                    IsCarry = isCarry,
                    IsTank = isTank,
                    RecommendedItems = isCarry ? carryKit : (isTank ? tankKit : []),
                };
            }).ToList();

            MetaClusteringService.AssignDefaultHexPositions(compUnits, champByApi);
            var activeTraits = MetaClusteringService.ComputeActiveTraits(compUnits, catalog);

            var avgPlace = avgPlaces[Math.Min(i, avgPlaces.Length - 1)];
            var top4 = Math.Round(Math.Clamp((5.5 - avgPlace) * 35.0, 42.0, 68.0), 1);
            var win = Math.Round(Math.Clamp((5.0 - avgPlace) * 14.0, 8.0, 22.0), 1);

            var compName = playstyle == "Reroll"
                ? $"{mainCarry.Name} Reroll"
                : $"{group.Trait} {mainCarry.Name}";

            var levelingGuide = playstyle switch
            {
                "Reroll" => "Lên 6 ở 3-2 (hoặc 7 ở 4-1 nếu carry 3 vàng), slow roll trên 50 vàng lấy 3★ rồi đẩy cấp hoàn thiện khung.",
                "Fast 9" => "Giữ máu bằng khung tạm mạnh ở 6-7, lên 8 ở 4-2 giữ tiền lên 9 roll tướng 5 vàng.",
                _ => "2-1 lên 4, 2-5 lên 5, 3-2 lên 6, 4-2 lên 8 roll mạnh tìm chủ lực 4 vàng 2★."
            };

            comps.Add(new MetaComp
            {
                Id = $"starter-{catalog.SetNumber}-{i + 1}",
                Name = compName,
                Tier = tiers[Math.Min(i, tiers.Length - 1)],
                Playstyle = playstyle,
                AvgPlacement = avgPlace,
                Top4Rate = top4,
                WinRate = win,
                PickRate = Math.Round(12.5 - i * 0.9, 1),
                SampleCount = 0,
                Units = compUnits,
                ActiveTraits = activeTraits,
                LevelingGuide = levelingGuide,
                TeamPlannerCode = TeamPlannerCodeService.Encode(compUnits, catalog),
                Notes = "Đội hình khởi tạo tự động từ dữ liệu Set hiện tại. Nhập Riot API Key trong Cài đặt để cập nhật số liệu Thách Đấu thực tế.",
                IsCustom = false,
                IsPinned = false
            });
        }

        return new MetaSnapshot
        {
            SetNumber = catalog.SetNumber,
            PatchVersion = catalog.PatchVersion,
            Region = "Starter",
            SampleMatchCount = 0,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            Source = $"Starter (Khởi tạo từ Patch {catalog.PatchVersion})",
            Comps = comps
        };
    }

    private static List<string> PickMatchingItems(List<ItemInfo> completedItems, string[] keywords)
    {
        var result = new List<string>();
        foreach (var kw in keywords)
        {
            var match = completedItems.FirstOrDefault(i =>
                !i.IsEmblem && i.ApiName.Contains(kw, StringComparison.OrdinalIgnoreCase));
            if (match != null && !result.Contains(match.ApiName, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(match.ApiName);
            }
        }

        if (result.Count < 3)
        {
            foreach (var it in completedItems.Where(i => !i.IsEmblem))
            {
                if (!result.Contains(it.ApiName, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(it.ApiName);
                    if (result.Count >= 3) break;
                }
            }
        }

        return result;
    }
}
