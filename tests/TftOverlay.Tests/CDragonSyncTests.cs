using TftOverlay.Core.Services;
using TftOverlay.Core.Storage;

namespace TftOverlay.Tests;

public sealed class CDragonSyncTests
{
    private const string SampleTeamPlannerJson = """
    {
      "TFTSet17": [
        {
          "character_id": "TFT17_Briar",
          "tier": 1,
          "display_name": "Briar",
          "team_planner_code": 14,
          "squareIconPath": "/lol-game-data/assets/ASSETS/Characters/TFT17_Briar/HUD/TFT17_Briar_Square.jpg"
        }
      ],
      "TFTSet18": [
        {
          "character_id": "DA_Gromp18_AP",
          "tier": 2,
          "display_name": "Cóc Thành Tinh",
          "team_planner_code": 1026,
          "squareIconPath": "/lol-game-data/assets/ASSETS/Characters/TFT18_Gromp/TFT18_Gromp_Square.TFT_Set18.jpg"
        }
      ]
    }
    """;

    private const string SampleViVnJson = """
    {
      "items": [
        {
          "apiName": "TFT_Item_BFSword",
          "name": "Kiếm B.F.",
          "desc": "+10% SMCK",
          "icon": "assets/maps/tft/icons/items/hexcore/tft_item_bfsword.tex",
          "composition": []
        },
        {
          "apiName": "TFT_Item_ChainVest",
          "name": "Giáp Lưới",
          "desc": "+20 Giáp",
          "icon": "assets/maps/tft/icons/items/hexcore/tft_item_chainvest.tex",
          "composition": []
        },
        {
          "apiName": "TFT_Item_FryingPan",
          "name": "Chảo Vàng",
          "desc": "Ghép Ấn",
          "icon": "assets/maps/tft/icons/items/hexcore/tft_item_fryingpan.tex",
          "composition": []
        },
        {
          "apiName": "TFT_Item_GuardianAngel",
          "name": "Áo Choàng Bóng Tối",
          "desc": "Gây sát thương<br>%i:scaleAD% +@BonusAD@%.",
          "icon": "assets/maps/tft/icons/items/hexcore/tft_item_guardianangel.tex",
          "composition": ["TFT_Item_BFSword", "TFT_Item_ChainVest"]
        },
        {
          "apiName": "DA_18_EmblemVanguard",
          "name": "Ấn Tiên Phong",
          "desc": "Chủ sở hữu nhận tộc <b>Tiên Phong</b>.",
          "icon": "assets/maps/particles/tft/item_icons/traits/spatula/set18/da_18_emblemvanguard.tex",
          "composition": ["DA_Component_FryingPan", "DA_Component_ChainVest"]
        },
        {
          "apiName": "TFT15_Item_BastionEmblemItem",
          "name": "Ấn Can Trường (Mùa cũ)",
          "desc": "Không thuộc Set 18",
          "icon": "assets/old.tex",
          "composition": ["TFT_Item_FryingPan", "TFT_Item_ChainVest"]
        }
      ],
      "sets": {
        "17": {
          "champions": [
            {
              "apiName": "TFT17_Briar",
              "name": "Briar",
              "cost": 1,
              "traits": ["Siêu Thú", "Vô Pháp"],
              "tileIcon": "assets/characters/tft17_briar/hud/tft17_briar_square.tex"
            }
          ],
          "traits": [
            {
              "apiName": "TFT17_AnimaSquad",
              "name": "Siêu Thú",
              "icon": "assets/ux/traiticons/trait_icon_17_animasquad.tex",
              "effects": [{"minUnits": 3, "maxUnits": 5, "style": 1}]
            }
          ]
        },
        "18": {
          "champions": [
            {
              "apiName": "DA_Gromp18_AP",
              "name": "Cóc Thành Tinh",
              "cost": 2,
              "traits": ["Quái Rừng", "Thích Ứng"],
              "icon": "{f3b734c3102f71ed}",
              "tileIcon": "assets/characters/tft18_gromp/tft18_gromp_square.tex"
            },
            {
              "apiName": "TFT18_NoTraitsDummy",
              "name": "Dummy",
              "cost": 0,
              "traits": [],
              "tileIcon": ""
            }
          ],
          "traits": [
            {
              "apiName": "DA_Riftbeast18",
              "name": "Quái Rừng",
              "icon": "assets/ux/traiticons/trait_icon_18_riftbeast.tex",
              "effects": [
                {"minUnits": 2, "maxUnits": 4, "style": 1},
                {"minUnits": null, "maxUnits": null, "style": null}
              ]
            }
          ]
        }
      }
    }
    """;

    [Fact]
    public void ParseCatalog_AutoSelectsLatestSet18_AndNormalizesDaComponents()
    {
        var catalog = CDragonSyncService.ParseCatalog(SampleViVnJson, SampleTeamPlannerJson, "16.23.1");

        Assert.Equal(18, catalog.SetNumber);
        Assert.Equal("TFTSet18", catalog.SetKey);
        Assert.Contains(18, catalog.AvailableSets);
        Assert.Contains(17, catalog.AvailableSets);

        // Only playable champion parsed (dummy excluded)
        Assert.Single(catalog.Champions);
        Assert.Equal("DA_Gromp18_AP", catalog.Champions[0].ApiName);
        Assert.Equal(1026, catalog.Champions[0].TeamPlannerCode);
        Assert.EndsWith(".png", catalog.Champions[0].IconUrl);

        // Set 18 DA_Component_* emblem normalized to TFT_Item_*; Set 15 emblem filtered out
        Assert.Equal(3, catalog.BaseComponents.Count);
        Assert.Equal(2, catalog.CompletedItems.Count);
        var emblem = Assert.Single(catalog.CompletedItems, i => i.ApiName == "DA_18_EmblemVanguard");
        Assert.True(emblem.IsEmblem);
        Assert.Equal(["TFT_Item_FryingPan", "TFT_Item_ChainVest"], emblem.Composition);
        Assert.Equal("Chủ sở hữu nhận tộc Tiên Phong.", emblem.Description);

        var ga = Assert.Single(catalog.CompletedItems, i => i.ApiName == "TFT_Item_GuardianAngel");
        Assert.DoesNotContain("<br>", ga.Description);
        Assert.DoesNotContain("%i:", ga.Description);
        Assert.DoesNotContain("@BonusAD@", ga.Description);
    }

    [Fact]
    public void ParseCatalog_CanOverridePreferredSet17()
    {
        var catalog = CDragonSyncService.ParseCatalog(SampleViVnJson, SampleTeamPlannerJson, "16.23.1", preferredSetNumber: 17);

        Assert.Equal(17, catalog.SetNumber);
        Assert.Single(catalog.Champions);
        Assert.Equal("TFT17_Briar", catalog.Champions[0].ApiName);
        Assert.Equal(14, catalog.Champions[0].TeamPlannerCode);
    }

    [Fact]
    public void ConvertIconUrl_HandlesTexDdsHashAndTeamPlannerFallback()
    {
        Assert.Equal(
            "https://raw.communitydragon.org/latest/game/assets/characters/tft17_briar/hud/tft17_briar_square.png",
            CDragonSyncService.ConvertIconUrl("assets/characters/tft17_briar/hud/TFT17_Briar_Square.tex"));

        Assert.Equal(
            "https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/assets/characters/tft18_gromp/tft18_gromp_square.tft_set18.jpg",
            CDragonSyncService.ConvertIconUrl("{f3b734c3102f71ed}", "/lol-game-data/assets/ASSETS/Characters/TFT18_Gromp/TFT18_Gromp_Square.TFT_Set18.jpg"));
    }

    [Fact]
    public void ParseDDragonCatalog_ParsesSet19ChampionsTraitsAndCraftableRecipes()
    {
        const string ddChamp = """
        {
          "data": {
            "DA_19_Ahri": { "id": "DA_19_Ahri", "name": "Ahri", "cost": 4, "image": { "icon": "DA_19_Ahri.png", "full": "DA_19_Ahri_Splash.png" } },
            "DA_Swain19": { "id": "DA_Swain19", "name": "Swain", "cost": 4, "image": { "icon": "DA_Swain19.png", "full": "DA_Swain19_Splash.png" } }
          }
        }
        """;
        const string ddTrait = """
        {
          "data": {
            "DA_Arcanist19": { "id": "DA_Arcanist19", "name": "Pháp Sư", "image": { "full": "DA_Arcanist19.png" } }
          }
        }
        """;
        const string ddItem = """
        {
          "data": {
            "DA_Component_BFSword": { "id": "DA_Component_BFSword", "name": "Kiếm B.F.", "image": { "full": "DA_Component_BFSword.png" } },
            "DA_Component_RecurveBow": { "id": "DA_Component_RecurveBow", "name": "Cung Gỗ", "image": { "full": "DA_Component_RecurveBow.png" } },
            "DA_Component_NegatronCloak": { "id": "DA_Component_NegatronCloak", "name": "Áo Choàng Bạc", "image": { "full": "DA_Component_NegatronCloak.png" } },
            "DA_Component_SparringGloves": { "id": "DA_Component_SparringGloves", "name": "Găng Đấu Tập", "image": { "full": "DA_Component_SparringGloves.png" } },
            "DA_InfinityEdge": { "id": "DA_InfinityEdge", "name": "Vô Cực Kiếm", "image": { "full": "DA_InfinityEdge.png" } },
            "DA_KrakensFury": { "id": "DA_KrakensFury", "name": "Thịnh Nộ Thủy Quái", "image": { "full": "DA_KrakensFury.png" } },
            "DA_Arcanist19_Emblem": { "id": "DA_Arcanist19_Emblem", "name": "Ấn Pháp Sư", "image": { "full": "DA_Arcanist19_Emblem.png" } }
          }
        }
        """;

        var catalog = CDragonSyncService.ParseDDragonCatalog(ddChamp, ddTrait, ddItem, SampleTeamPlannerJson, "16.23.1");

        Assert.Equal(19, catalog.SetNumber);
        Assert.Equal(2, catalog.Champions.Count);
        Assert.Equal("https://ddragon.leagueoflegends.com/cdn/16.23.1/img/tft-champion/DA_19_Ahri.png", catalog.Champions[0].IconUrl);
        Assert.Single(catalog.Traits);
        Assert.Equal("Pháp Sư", catalog.Traits[0].Name);
        Assert.Equal(4, catalog.BaseComponents.Count);
        Assert.Contains(catalog.BaseComponents, b => b.ApiName == "TFT_Item_BFSword");

        var ie = Assert.Single(catalog.CompletedItems, i => i.ApiName == "DA_InfinityEdge");
        Assert.Equal(["TFT_Item_BFSword", "TFT_Item_SparringGloves"], ie.Composition);

        var kraken = Assert.Single(catalog.CompletedItems, i => i.ApiName == "DA_KrakensFury");
        Assert.Equal(["TFT_Item_RecurveBow", "TFT_Item_NegatronCloak"], kraken.Composition);

        var emblem = Assert.Single(catalog.CompletedItems, i => i.ApiName == "DA_Arcanist19_Emblem");
        Assert.True(emblem.IsEmblem);
    }

    [Fact]
    public async Task SyncAsync_LiveDDragon_PullsLatestSetQuickly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-ddragon-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            var service = new CDragonSyncService(http, paths);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var catalog = await service.SyncAsync();
            sw.Stop();

            Assert.True(catalog.SetNumber >= 19, $"Expected Set >= 19, got {catalog.SetNumber}");
            Assert.True(catalog.Champions.Count >= 80, $"Expected >= 80 champions, got {catalog.Champions.Count}");
            Assert.Equal(10, catalog.BaseComponents.Count);
            Assert.True(catalog.CompletedItems.Count(i => i.Composition.Count == 2) >= 39);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"Live DataDragon sync took too long: {sw.Elapsed}");
            Assert.True(File.Exists(paths.GetStaticCatalogPath(catalog.SetNumber)));

            var starter = StarterMetaGenerator.Generate(catalog);
            Assert.True(starter.Comps.Count >= 4);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SyncAsync_LiveCDragon_PullsRealVietnameseCatalogAndSaves()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-cdragon-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            var service = new CDragonSyncService(http, paths);

            var catalog = await service.SyncAsync(preferredSetNumber: 18);

            Assert.Equal(18, catalog.SetNumber);
            Assert.True(catalog.Champions.Count >= 50, $"Expected >= 50 champions, got {catalog.Champions.Count}");
            Assert.Equal(10, catalog.BaseComponents.Count);
            Assert.True(catalog.CompletedItems.Count >= 40);
            Assert.Contains(catalog.Champions, c => c.TeamPlannerCode > 0);
            Assert.True(File.Exists(paths.GetStaticCatalogPath(catalog.SetNumber)));

            var starter = StarterMetaGenerator.Generate(catalog);
            Assert.True(starter.Comps.Count >= 5);
            Assert.All(starter.Comps, c => Assert.StartsWith("02", c.TeamPlannerCode));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
