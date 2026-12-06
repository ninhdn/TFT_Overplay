using System.Net;
using System.Text.Json;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;
using TftOverlay.Core.Storage;

namespace TftOverlay.Tests;

public sealed class StarterMetaGeneratorAndStorageTests
{
    private sealed class MockCrawlerHandler : HttpMessageHandler
    {
        public int MatchDetailCalls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!.AbsoluteUri;

            if (uri.Contains("/tft/league/v1/challenger"))
            {
                var league = new LeagueListDto
                {
                    Tier = "CHALLENGER",
                    Entries =
                    [
                        new LeagueEntryDto { Puuid = null, SummonerId = "SUM_1", LeaguePoints = 1200 },
                        new LeagueEntryDto { Puuid = "PUUID_2", SummonerId = null, LeaguePoints = 1100 }
                    ]
                };
                return Task.FromResult(JsonOk(league));
            }

            if (uri.Contains("/tft/league/v1/grandmaster") || uri.Contains("/tft/league/v1/master"))
            {
                return Task.FromResult(JsonOk(new LeagueListDto { Entries = [] }));
            }

            if (uri.Contains("/tft/summoner/v1/summoners/SUM_1"))
            {
                return Task.FromResult(JsonOk(new SummonerDto { Id = "SUM_1", Puuid = "PUUID_1" }));
            }

            if (uri.Contains("/ids"))
            {
                return Task.FromResult(JsonOk(new List<string> { "VN2_M1", "VN2_M2", "VN2_M3" }));
            }

            if (uri.Contains("/tft/match/v1/matches/VN2_M"))
            {
                MatchDetailCalls++;
                var matchId = uri.Split('/').Last();
                var match = new MatchDto
                {
                    Metadata = new MatchMetadataDto { MatchId = matchId },
                    Info = new MatchInfoDto
                    {
                        QueueId = 1100,
                        TftSetNumber = 18,
                        Participants =
                        [
                            MakeParticipant(1, "C_A", "C_B", "C_C", "C_D"),
                            MakeParticipant(2, "C_A", "C_B", "C_C", "C_D")
                        ]
                    }
                };
                return Task.FromResult(JsonOk(match));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static ParticipantDto MakeParticipant(int placement, params string[] units) => new()
        {
            Placement = placement,
            Level = 8,
            Units = units.Select(u => new UnitDto { CharacterId = u, Tier = 2, ItemNames = ["TFT_Item_InfinityEdge"] }).ToList(),
            Traits = [new TraitDto { Name = "T_Core", NumUnits = 4, TierCurrent = 2 }]
        };

        private static HttpResponseMessage JsonOk<T>(T obj) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(obj, JsonFileStore.DefaultOptions))
        };
    }

    [Fact]
    public void StarterMetaGenerator_CreatesCohesiveValidCompsFromCatalog()
    {
        var catalog = new StaticCatalog
        {
            SetNumber = 18,
            PatchVersion = "16.23.1",
            Champions = Enumerable.Range(1, 12).Select(i => new ChampionInfo
            {
                ApiName = $"TFT18_C{i}",
                Name = $"Tướng {i}",
                Cost = (i % 5) + 1,
                Traits = i <= 6 ? ["Tộc A", "Hệ X"] : ["Tộc B", "Hệ X"],
                TeamPlannerCode = 100 + i
            }).ToList(),
            Traits =
            [
                new TraitInfo { ApiName = "TA", Name = "Tộc A", Breakpoints = [new TraitBreakpoint { MinUnits = 3, Style = 1 }] },
                new TraitInfo { ApiName = "TB", Name = "Tộc B", Breakpoints = [new TraitBreakpoint { MinUnits = 3, Style = 1 }] }
            ],
            CompletedItems =
            [
                new ItemInfo { ApiName = "TFT_Item_InfinityEdge", Name = "Vô Cực Kiếm" },
                new ItemInfo { ApiName = "TFT_Item_WarmogsArmor", Name = "Giáp Máu" },
                new ItemInfo { ApiName = "TFT_Item_RabadonsDeathcap", Name = "Mũ Phù Thủy" }
            ]
        };

        var snapshot = StarterMetaGenerator.Generate(catalog);

        Assert.True(snapshot.Comps.Count >= 2);
        foreach (var comp in snapshot.Comps)
        {
            Assert.True(comp.Units.Count >= 6);
            Assert.StartsWith("02", comp.TeamPlannerCode);
            Assert.EndsWith("TFTSet18", comp.TeamPlannerCode);
            Assert.Contains(comp.Units, u => u.IsCarry);
            var hexes = comp.Units.Select(u => (u.Row, u.Col)).ToHashSet();
            Assert.Equal(comp.Units.Count, hexes.Count);
        }
    }

    [Fact]
    public void Storage_AtomicSave_CorruptedFallback_AndSettingsClamp()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-store-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            var store = new SettingsStore(paths);

            var settings = new AppSettings
            {
                Region = "invalid",
                MatchSampleSize = 9999,
                OverlayOpacity = 0.1,
                RiotApiKey = "DUMMY-KEY"
            };
            store.Save(settings);

            var loaded = store.Load();
            Assert.Equal("VN2", loaded.Region);
            Assert.Equal(200, loaded.MatchSampleSize);
            Assert.Equal(0.50, loaded.OverlayOpacity);

            // Corrupt file should fall back cleanly to defaults without throwing
            File.WriteAllText(paths.SettingsPath, "{ not valid json !!!");
            var recovered = store.Load();
            Assert.Equal("VN2", recovered.Region);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task MetaCrawlerService_FallsBackToSummonerIdAndReusesMatchCache()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-crawl-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            var handler = new MockCrawlerHandler();
            using var http = new HttpClient(handler);
            var limiter = new RiotRateLimiter(utcNow: () => DateTimeOffset.UtcNow, delayAsync: (_, _) => Task.CompletedTask);
            var riot = new RiotApiClient(http, limiter);
            var crawler = new MetaCrawlerService(riot, paths);

            var catalog = new StaticCatalog
            {
                SetNumber = 18,
                PatchVersion = "16.23.1",
                Champions =
                [
                    new ChampionInfo { ApiName = "C_A", Name = "A", Cost = 4, TeamPlannerCode = 11 },
                    new ChampionInfo { ApiName = "C_B", Name = "B", Cost = 3, TeamPlannerCode = 12 },
                    new ChampionInfo { ApiName = "C_C", Name = "C", Cost = 2, TeamPlannerCode = 13 },
                    new ChampionInfo { ApiName = "C_D", Name = "D", Cost = 1, TeamPlannerCode = 14 }
                ],
                CompletedItems = [new ItemInfo { ApiName = "TFT_Item_InfinityEdge", Name = "IE" }]
            };

            var snap1 = await crawler.CrawlAndBuildMetaAsync("VN2", "DUMMY-KEY", catalog, targetMatchCount: 10);
            Assert.Equal(3, handler.MatchDetailCalls);
            Assert.Single(snap1.Comps);

            // Second crawl should reuse cached matches and make 0 additional match-detail calls
            var snap2 = await crawler.CrawlAndBuildMetaAsync("VN2", "DUMMY-KEY", catalog, targetMatchCount: 10);
            Assert.Equal(3, handler.MatchDetailCalls);
            Assert.Single(snap2.Comps);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Storage_ConcurrentSaveAtomic_NeverThrowsAccessDeniedOrLeavesTempFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-concurrent-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            var store = new SettingsStore(paths);

            var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
            {
                var s = new AppSettings { OverlayOpacity = 0.5 + (i % 5) * 0.1, MatchSampleSize = 40 + i };
                await store.SaveAsync(s);
            }));

            await Task.WhenAll(tasks);

            var loaded = await store.LoadAsync();
            Assert.InRange(loaded.MatchSampleSize, 40, 60);
            var tmpFiles = Directory.GetFiles(tempDir, "*.tmp");
            Assert.Empty(tmpFiles);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void StarterMetaGenerator_GeneratesCompsWhenChampionTraitsAreEmpty()
    {
        var catalog = new StaticCatalog
        {
            SetNumber = 19,
            PatchVersion = "16.23.1",
            Champions = Enumerable.Range(1, 16).Select(i => new ChampionInfo
            {
                ApiName = $"DA_Unit{i}",
                Name = $"Tướng {i}",
                Cost = ((i - 1) % 5) + 1,
                Traits = []
            }).ToList(),
            CompletedItems =
            [
                new ItemInfo { ApiName = "DA_InfinityEdge", Name = "Vô Cực Kiếm" },
                new ItemInfo { ApiName = "DA_WarmogsArmor", Name = "Giáp Máu" },
                new ItemInfo { ApiName = "DA_RabadonsDeathcap", Name = "Mũ Phù Thủy" }
            ]
        };

        var snap = StarterMetaGenerator.Generate(catalog);
        Assert.True(snap.Comps.Count >= 2);
        Assert.All(snap.Comps, c => Assert.True(c.Units.Count >= 4));
    }

    private sealed class DiamondFallbackHandler : HttpMessageHandler
    {
        public bool DiamondCalled { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!.AbsoluteUri;
            if (uri.Contains("/challenger") || uri.Contains("/grandmaster") || uri.Contains("/master"))
            {
                return Task.FromResult(JsonOk(new LeagueListDto { Entries = [] }));
            }
            if (uri.Contains("/entries/DIAMOND/I"))
            {
                DiamondCalled = true;
                return Task.FromResult(JsonOk(new List<LeagueEntryDto> { new() { Puuid = "D_PUUID", LeaguePoints = 85 } }));
            }
            if (uri.Contains("/ids"))
            {
                return Task.FromResult(JsonOk(new List<string> { "VN2_D1" }));
            }
            if (uri.Contains("/matches/VN2_D1"))
            {
                var match = new MatchDto
                {
                    Metadata = new MatchMetadataDto { MatchId = "VN2_D1" },
                    Info = new MatchInfoDto
                    {
                        QueueId = 1100,
                        TftSetNumber = 19,
                        GameDatetime = 1796556699942L,
                        Participants =
                        [
                            new ParticipantDto
                            {
                                Placement = 1,
                                Level = 8,
                                Units =
                                [
                                    new UnitDto { CharacterId = "C_A", Tier = 2, ItemNames = ["DA_InfinityEdge"] },
                                    new UnitDto { CharacterId = "C_B", Tier = 2, ItemNames = [] },
                                    new UnitDto { CharacterId = "C_C", Tier = 2, ItemNames = [] },
                                    new UnitDto { CharacterId = "C_D", Tier = 2, ItemNames = [] }
                                ],
                                Traits = [new TraitDto { Name = "DA_Arcanist19", NumUnits = 4, TierCurrent = 2 }]
                            }
                        ]
                    }
                };
                return Task.FromResult(JsonOk(match));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage JsonOk<T>(T obj) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(obj, JsonFileStore.DefaultOptions))
        };
    }

    [Fact]
    public async Task MetaCrawlerService_FallsBackToDiamondWhenHighTiersEmpty()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-diamond-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            var handler = new DiamondFallbackHandler();
            using var http = new HttpClient(handler);
            var limiter = new RiotRateLimiter(utcNow: () => DateTimeOffset.UtcNow, delayAsync: (_, _) => Task.CompletedTask);
            var crawler = new MetaCrawlerService(new RiotApiClient(http, limiter), paths);

            var raw = await crawler.CrawlRankedMatchesAsync("VN2", "DUMMY-KEY", preferredSetNumber: 18, targetMatchCount: 10);

            Assert.True(handler.DiamondCalled);
            Assert.Equal(19, raw.DetectedSetNumber);
            Assert.Single(raw.Matches);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
