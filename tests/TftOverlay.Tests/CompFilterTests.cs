using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.Tests;

public sealed class CompFilterTests
{
    private static StaticCatalog BuildCatalog() => new()
    {
        SetNumber = 18,
        Champions =
        [
            new ChampionInfo { ApiName = "C_Jhin", Name = "Jhin", Cost = 4, Traits = ["Xạ Thủ"] },
            new ChampionInfo { ApiName = "C_Ahri", Name = "Ahri", Cost = 4, Traits = ["Pháp Sư"] },
            new ChampionInfo { ApiName = "C_Darius", Name = "Darius", Cost = 3, Traits = ["Đế Chế"] }
        ],
        CompletedItems =
        [
            new ItemInfo
            {
                ApiName = "TFT_Item_Deathblade",
                Name = "Kiếm Tử Thần",
                Composition = ["TFT_Item_BFSword", "TFT_Item_BFSword"]
            },
            new ItemInfo
            {
                ApiName = "TFT_Item_HextechGunblade",
                Name = "Kiếm Súng Hextech",
                Composition = ["TFT_Item_BFSword", "TFT_Item_NeedlesslyLargeRod"]
            },
            new ItemInfo
            {
                ApiName = "TFT_Item_RabadonsDeathcap",
                Name = "Mũ Phù Thủy Rabadon",
                Composition = ["TFT_Item_NeedlesslyLargeRod", "TFT_Item_NeedlesslyLargeRod"]
            }
        ]
    };

    private static List<MetaComp> BuildComps() =>
    [
        new MetaComp
        {
            Id = "comp1",
            Name = "Xạ Thủ Jhin",
            Tier = "S",
            Playstyle = "Fast 8",
            AvgPlacement = 3.9,
            Top4Rate = 62,
            WinRate = 16,
            Units = [new CompUnit { ChampionApiName = "C_Jhin", IsCarry = true, RecommendedItems = ["TFT_Item_Deathblade"] }],
            ActiveTraits = [new CompTraitSummary { TraitName = "Xạ Thủ", Count = 4, ActiveMinUnits = 4 }]
        },
        new MetaComp
        {
            Id = "comp2",
            Name = "Pháp Sư Ahri",
            Tier = "A",
            Playstyle = "Fast 8",
            AvgPlacement = 4.2,
            Top4Rate = 55,
            WinRate = 12,
            IsPinned = true,
            Units = [new CompUnit { ChampionApiName = "C_Ahri", IsCarry = true, RecommendedItems = ["TFT_Item_HextechGunblade", "TFT_Item_RabadonsDeathcap"] }],
            ActiveTraits = [new CompTraitSummary { TraitName = "Pháp Sư", Count = 4, ActiveMinUnits = 4 }]
        },
        new MetaComp
        {
            Id = "comp3",
            Name = "Đế Chế Darius",
            Tier = "B",
            Playstyle = "Reroll",
            AvgPlacement = 4.5,
            Top4Rate = 49,
            WinRate = 18,
            IsCustom = true,
            Units = [new CompUnit { ChampionApiName = "C_Darius", IsCarry = true, RecommendedItems = [] }],
            ActiveTraits = [new CompTraitSummary { TraitName = "Đế Chế", Count = 2, ActiveMinUnits = 2 }]
        }
    ];

    [Fact]
    public void SearchText_SupportsVietnameseAccentInsensitiveMatching()
    {
        var catalog = BuildCatalog();
        var comps = BuildComps();

        var criteria = new CompFilterCriteria { SearchText = "xa thu" };
        var res1 = CompFilterService.FilterAndSort(comps, catalog, criteria);
        Assert.Single(res1);
        Assert.Equal("comp1", res1[0].Id);

        criteria.SearchText = "de che";
        var res2 = CompFilterService.FilterAndSort(comps, catalog, criteria);
        Assert.Single(res2);
        Assert.Equal("comp3", res2[0].Id);
    }

    [Fact]
    public void ComponentFilter_RespectsMultiComponentCounts()
    {
        var catalog = BuildCatalog();
        var comps = BuildComps();

        // 2x BFSword only matches Deathblade (comp1), NOT Gunblade (comp2 only has 1 BFSword)
        var criteria = new CompFilterCriteria();
        criteria.SelectedComponentApis.Add("TFT_Item_BFSword");
        criteria.SelectedComponentApis.Add("TFT_Item_BFSword");

        var res = CompFilterService.FilterAndSort(comps, catalog, criteria);
        Assert.Single(res);
        Assert.Equal("comp1", res[0].Id);
    }

    [Fact]
    public void PinnedCompsAlwaysSortFirst_AndCustomPlaystyleFiltersProperly()
    {
        var catalog = BuildCatalog();
        var comps = BuildComps();

        var allRes = CompFilterService.FilterAndSort(comps, catalog, new CompFilterCriteria());
        Assert.Equal("comp2", allRes[0].Id); // IsPinned=true beats Tier S

        var customCriteria = new CompFilterCriteria { Playstyle = "Bài tủ" };
        var customRes = CompFilterService.FilterAndSort(comps, catalog, customCriteria);
        Assert.Equal(2, customRes.Count); // comp2 (pinned) + comp3 (custom)
    }
}
