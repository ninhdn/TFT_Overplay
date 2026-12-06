using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.Tests;

public sealed class MetaClusteringTests
{
    private static StaticCatalog BuildTestCatalog() => new()
    {
        SetNumber = 18,
        PatchVersion = "16.23.1",
        Champions =
        [
            // Archetype 1: Xạ Thủ Fast 8
            new ChampionInfo { ApiName = "C_Sniper4", Name = "Xạ Thủ Chủ Lực", Cost = 4, Traits = ["Xạ Thủ", "Vệ Quân"], TeamPlannerCode = 101 },
            new ChampionInfo { ApiName = "C_Tank4", Name = "Vệ Quân Giáp", Cost = 4, Traits = ["Vệ Quân"], TeamPlannerCode = 102 },
            new ChampionInfo { ApiName = "C_Sniper2", Name = "Xạ Thủ Nhỏ", Cost = 2, Traits = ["Xạ Thủ"], TeamPlannerCode = 103 },
            new ChampionInfo { ApiName = "C_Tank2", Name = "Đỡ Đòn", Cost = 2, Traits = ["Vệ Quân"], TeamPlannerCode = 104 },
            new ChampionInfo { ApiName = "C_Sup3", Name = "Hỗ Trợ", Cost = 3, Traits = ["Xạ Thủ", "Học Giả"], TeamPlannerCode = 105 },
            new ChampionInfo { ApiName = "C_Flex3", Name = "Đấu Sĩ", Cost = 3, Traits = ["Vệ Quân"], TeamPlannerCode = 106 },

            // Archetype 2: Reroll 2-cost 3-star
            new ChampionInfo { ApiName = "R_Carry2", Name = "Briar Reroll", Cost = 2, Traits = ["Vô Pháp", "Quái Rừng"], TeamPlannerCode = 201 },
            new ChampionInfo { ApiName = "R_Tank2", Name = "Sói Reroll", Cost = 2, Traits = ["Quái Rừng"], TeamPlannerCode = 202 },
            new ChampionInfo { ApiName = "R_Unit1", Name = "Mầm Non", Cost = 1, Traits = ["Quái Rừng", "Vô Pháp"], TeamPlannerCode = 203 },
            new ChampionInfo { ApiName = "R_Unit3", Name = "Sát Thủ", Cost = 3, Traits = ["Vô Pháp"], TeamPlannerCode = 204 },
            new ChampionInfo { ApiName = "R_Unit4", Name = "Hộ Vệ", Cost = 4, Traits = ["Quái Rừng"], TeamPlannerCode = 205 },
            new ChampionInfo { ApiName = "R_Unit1b", Name = "Sỏi", Cost = 1, Traits = ["Quái Rừng"], TeamPlannerCode = 206 },

            // Archetype 3: Fast 9 AP Legendary
            new ChampionInfo { ApiName = "L_Carry5", Name = "Pháp Sư Huyền Thoại", Cost = 5, Traits = ["Pháp Sư", "Học Giả"], TeamPlannerCode = 301 },
            new ChampionInfo { ApiName = "L_Tank5", Name = "Khổng Lồ 5 Tiền", Cost = 5, Traits = ["Khổng Lồ"], TeamPlannerCode = 302 },
            new ChampionInfo { ApiName = "L_Unit4", Name = "Pháp Sư 4 Tiền", Cost = 4, Traits = ["Pháp Sư"], TeamPlannerCode = 303 },
            new ChampionInfo { ApiName = "L_Unit3", Name = "Học Giả 3 Tiền", Cost = 3, Traits = ["Học Giả"], TeamPlannerCode = 304 },
            new ChampionInfo { ApiName = "L_Unit2", Name = "Pháp Sư 2 Tiền", Cost = 2, Traits = ["Pháp Sư"], TeamPlannerCode = 305 },
            new ChampionInfo { ApiName = "L_Unit4b", Name = "Khổng Lồ 4 Tiền", Cost = 4, Traits = ["Khổng Lồ"], TeamPlannerCode = 306 },

            // Archetype 4: Niche B/C-tier
            new ChampionInfo { ApiName = "N_Carry4", Name = "Thợ Săn", Cost = 4, Traits = ["Thợ Săn"], TeamPlannerCode = 401 },
            new ChampionInfo { ApiName = "N_Unit1", Name = "Thợ Săn 1", Cost = 1, Traits = ["Thợ Săn"], TeamPlannerCode = 402 },
            new ChampionInfo { ApiName = "N_Unit2", Name = "Thợ Săn 2", Cost = 2, Traits = ["Thợ Săn"], TeamPlannerCode = 403 },
            new ChampionInfo { ApiName = "N_Unit3", Name = "Thợ Săn 3", Cost = 3, Traits = ["Thợ Săn"], TeamPlannerCode = 404 },
            new ChampionInfo { ApiName = "N_Tank3", Name = "Chắn Đòn", Cost = 3, Traits = ["Khổng Lồ"], TeamPlannerCode = 405 },
            new ChampionInfo { ApiName = "N_Tank2", Name = "Khiên", Cost = 2, Traits = ["Khổng Lồ"], TeamPlannerCode = 406 }
        ],
        Traits =
        [
            new TraitInfo { ApiName = "T_Sniper", Name = "Xạ Thủ", Breakpoints = [new TraitBreakpoint { MinUnits = 2, Style = 1 }] },
            new TraitInfo { ApiName = "T_Vanguard", Name = "Vệ Quân", Breakpoints = [new TraitBreakpoint { MinUnits = 2, Style = 1 }] },
            new TraitInfo { ApiName = "T_Rift", Name = "Quái Rừng", Breakpoints = [new TraitBreakpoint { MinUnits = 3, Style = 3 }] },
            new TraitInfo { ApiName = "T_Mage", Name = "Pháp Sư", Breakpoints = [new TraitBreakpoint { MinUnits = 3, Style = 3 }] }
        ],
        CompletedItems =
        [
            new ItemInfo { ApiName = "TFT_Item_InfinityEdge", Name = "Vô Cực Kiếm" },
            new ItemInfo { ApiName = "TFT_Item_LastWhisper", Name = "Cung Xanh" },
            new ItemInfo { ApiName = "TFT_Item_GuinsoosRageblade", Name = "Cuồng Đao" },
            new ItemInfo { ApiName = "TFT_Item_WarmogsArmor", Name = "Giáp Máu" },
            new ItemInfo { ApiName = "TFT_Item_GargoyleStoneplate", Name = "Thú Tượng" },
            new ItemInfo { ApiName = "TFT_Item_RabadonsDeathcap", Name = "Mũ Phù Thủy" },
            new ItemInfo { ApiName = "TFT_Item_SpearOfShojin", Name = "Ngọn Giáo Shojin" },
            new ItemInfo { ApiName = "TFT_Item_Bloodthirster", Name = "Huyết Kiếm" }
        ]
    };

    [Fact]
    public void BuildMetaSnapshot_SeparatesArchetypesAndComputesAccurateStatsAndHexBoard()
    {
        var catalog = BuildTestCatalog();
        var matches = new List<MatchDto>();

        // 120 matches, 8 participants each (2 per archetype per match -> 240 boards per archetype)
        for (var m = 0; m < 120; m++)
        {
            var participants = new List<ParticipantDto>();

            // Archetype 1: Fast 8 (placements 2 & 3 -> Avg 2.5, Top4 100%, Tier S)
            for (var copy = 0; copy < 2; copy++)
            {
                participants.Add(MakeBoard(
                    placement: copy == 0 ? 2 : 3,
                    level: 8,
                    [
                        ("C_Sniper4", 2, ["TFT_Item_InfinityEdge", "TFT_Item_LastWhisper", "TFT_Item_GuinsoosRageblade"]),
                        ("C_Tank4", 2, ["TFT_Item_WarmogsArmor", "TFT_Item_GargoyleStoneplate"]),
                        ("C_Sniper2", 2, []),
                        ("C_Tank2", 2, []),
                        ("C_Sup3", 2, []),
                        ("C_Flex3", 2, [])
                    ],
                    [("T_Sniper", 3, 2), ("T_Vanguard", 4, 2)]));
            }

            // Archetype 2: Reroll 2-cost 3-star (placements 1 & 4 -> Avg 2.5, Win 50%)
            for (var copy = 0; copy < 2; copy++)
            {
                participants.Add(MakeBoard(
                    placement: copy == 0 ? 1 : 4,
                    level: 7,
                    [
                        ("R_Carry2", 3, ["TFT_Item_Bloodthirster", "TFT_Item_InfinityEdge"]),
                        ("R_Tank2", 3, ["TFT_Item_WarmogsArmor"]),
                        ("R_Unit1", 2, []),
                        ("R_Unit3", 2, []),
                        ("R_Unit4", 2, []),
                        ("R_Unit1b", 2, [])
                    ],
                    [("T_Rift", 5, 3)]));
            }

            // Archetype 3: Fast 9 (placements 5 & 6 -> Avg 5.5, Tier C)
            for (var copy = 0; copy < 2; copy++)
            {
                participants.Add(MakeBoard(
                    placement: copy == 0 ? 5 : 6,
                    level: 9,
                    [
                        ("L_Carry5", 2, ["TFT_Item_RabadonsDeathcap", "TFT_Item_SpearOfShojin"]),
                        ("L_Tank5", 2, ["TFT_Item_GargoyleStoneplate"]),
                        ("L_Unit4", 2, []),
                        ("L_Unit3", 2, []),
                        ("L_Unit2", 2, []),
                        ("L_Unit4b", 2, [])
                    ],
                    [("T_Mage", 3, 2)]));
            }

            // Archetype 4: Niche (placements 7 & 8 -> Avg 7.5, Tier C)
            for (var copy = 0; copy < 2; copy++)
            {
                participants.Add(MakeBoard(
                    placement: copy == 0 ? 7 : 8,
                    level: 8,
                    [
                        ("N_Carry4", 2, ["TFT_Item_GuinsoosRageblade"]),
                        ("N_Unit1", 2, []),
                        ("N_Unit2", 2, []),
                        ("N_Unit3", 2, []),
                        ("N_Tank3", 2, []),
                        ("N_Tank2", 2, [])
                    ],
                    [("T_Hunter", 4, 2)]));
            }

            matches.Add(new MatchDto
            {
                Metadata = new MatchMetadataDto { MatchId = $"VN2_{m}" },
                Info = new MatchInfoDto { QueueId = 1100, TftSetNumber = 18, Participants = participants }
            });
        }

        var snapshot = MetaClusteringService.BuildMetaSnapshot(matches, catalog, "VN2");

        Assert.Equal(4, snapshot.Comps.Count);
        Assert.Equal(120, snapshot.SampleMatchCount);

        var sniperComp = Assert.Single(snapshot.Comps, c => c.Units.Any(u => u.ChampionApiName == "C_Sniper4"));
        Assert.Equal("S", sniperComp.Tier);
        Assert.Equal("Fast 8", sniperComp.Playstyle);
        Assert.Equal(2.5, sniperComp.AvgPlacement);
        Assert.Equal(100.0, sniperComp.Top4Rate);
        Assert.StartsWith("02", sniperComp.TeamPlannerCode);
        Assert.EndsWith("TFTSet18", sniperComp.TeamPlannerCode);

        var rerollComp = Assert.Single(snapshot.Comps, c => c.Units.Any(u => u.ChampionApiName == "R_Carry2"));
        Assert.Equal("Reroll", rerollComp.Playstyle);
        Assert.Equal(50.0, rerollComp.WinRate);
        Assert.Equal(3, rerollComp.Units.First(u => u.ChampionApiName == "R_Carry2").TargetStars);

        var fast9Comp = Assert.Single(snapshot.Comps, c => c.Units.Any(u => u.ChampionApiName == "L_Carry5"));
        Assert.Equal("Fast 9", fast9Comp.Playstyle);
        Assert.Equal("C", fast9Comp.Tier);

        // Verify valid non-overlapping hex positions on all comps
        foreach (var comp in snapshot.Comps)
        {
            var coords = new HashSet<(int, int)>();
            foreach (var u in comp.Units)
            {
                Assert.InRange(u.Row, 0, 3);
                Assert.InRange(u.Col, 0, 6);
                Assert.True(coords.Add((u.Row, u.Col)), $"Overlapping hex ({u.Row},{u.Col}) in comp {comp.Name}");
            }
        }
    }

    [Fact]
    public void BuildMetaSnapshot_Set19DaFormat_ResolvesTraitsFromBoardAndNormalizesItems()
    {
        var catalog = new StaticCatalog
        {
            SetNumber = 19,
            PatchVersion = "16.23.1",
            Champions =
            [
                new ChampionInfo { ApiName = "DA_Swain19", Name = "Swain", Cost = 4, Traits = [] },
                new ChampionInfo { ApiName = "DA_Vayne19", Name = "Vayne", Cost = 4, Traits = [] },
                new ChampionInfo { ApiName = "DA_Vladimir19", Name = "Vladimir", Cost = 2, Traits = [] },
                new ChampionInfo { ApiName = "DA_Pyke19", Name = "Pyke", Cost = 2, Traits = [] }
            ],
            Traits =
            [
                new TraitInfo { ApiName = "DA_Arcanist19", Name = "Pháp Sư" },
                new TraitInfo { ApiName = "DA_Renegade19", Name = "Nổi Loạn" }
            ],
            CompletedItems =
            [
                new ItemInfo { ApiName = "DA_InfinityEdge", Name = "Vô Cực Kiếm" },
                new ItemInfo { ApiName = "DA_KrakensFury", Name = "Thịnh Nộ Thủy Quái" },
                new ItemInfo { ApiName = "DA_Evenshroud", Name = "Giáp Vai Nguyệt Thần" }
            ]
        };

        var matches = Enumerable.Range(1, 3).Select(i => new MatchDto
        {
            Metadata = new MatchMetadataDto { MatchId = $"VN2_{i}" },
            Info = new MatchInfoDto
            {
                QueueId = 1100,
                TftSetNumber = 19,
                GameDatetime = 1796556699942L,
                Participants =
                [
                    MakeBoard(1, 8,
                        [
                            ("DA_Vayne19", 2, ["DA_InfinityEdge", "DA_KrakensFury"]),
                            ("DA_Swain19", 2, ["DA_Evenshroud"]),
                            ("DA_Vladimir19", 2, []),
                            ("DA_Pyke19", 2, [])
                        ],
                        [("DA_Arcanist19", 4, 2), ("DA_Renegade19", 2, 1)])
                ]
            }
        }).ToList();

        var snap = MetaClusteringService.BuildMetaSnapshot(matches, catalog, "VN2");

        var comp = Assert.Single(snap.Comps);
        Assert.NotNull(snap.LatestMatchUtc);
        Assert.Contains(comp.ActiveTraits, t => t.TraitName == "Pháp Sư" && t.Count == 4);
        Assert.Contains(comp.Units.First(u => u.ChampionApiName == "DA_Vayne19").RecommendedItems, i => i == "DA_InfinityEdge");
        Assert.StartsWith("Pháp Sư", comp.Name);
    }

    private static ParticipantDto MakeBoard(
        int placement,
        int level,
        (string Api, int Tier, string[] Items)[] units,
        (string Name, int Count, int Tier)[] traits)
    {
        return new ParticipantDto
        {
            Placement = placement,
            Level = level,
            Units = units.Select(u => new UnitDto
            {
                CharacterId = u.Api,
                Tier = u.Tier,
                ItemNames = [.. u.Items]
            }).ToList(),
            Traits = traits.Select(t => new TraitDto
            {
                Name = t.Name,
                NumUnits = t.Count,
                TierCurrent = t.Tier
            }).ToList()
        };
    }
}
