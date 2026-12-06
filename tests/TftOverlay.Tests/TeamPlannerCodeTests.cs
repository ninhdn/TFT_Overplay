using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.Tests;

public sealed class TeamPlannerCodeTests
{
    private static StaticCatalog BuildCatalog(int setNumber = 18) => new()
    {
        SetNumber = setNumber,
        Champions =
        [
            new ChampionInfo { ApiName = "Briar", Name = "Briar", Cost = 1, TeamPlannerCode = 14 },
            new ChampionInfo { ApiName = "Gromp", Name = "Cóc Thành Tinh", Cost = 2, TeamPlannerCode = 1026 }, // 0x402
            new ChampionInfo { ApiName = "Ahri", Name = "Ahri", Cost = 4, TeamPlannerCode = 255 }, // 0x0FF
            new ChampionInfo { ApiName = "NoCodeSummon", Name = "Summon", Cost = 1, TeamPlannerCode = 0 }
        ]
    };

    [Fact]
    public void EncodeAndDecode_RoundTripsHighHexCodes_AndSkipsZeroCodes()
    {
        var catalog = BuildCatalog(18);
        var code = TeamPlannerCodeService.Encode(catalog.Champions, 18);

        Assert.StartsWith("02", code);
        Assert.EndsWith("TFTSet18", code);
        Assert.Equal(2 + 30 + "TFTSet18".Length, code.Length);
        Assert.Contains("402", code); // 1026 in 3-digit hex

        var ok = TeamPlannerCodeService.TryDecode(code, catalog, out var decoded, out var setNum, out var error);

        Assert.True(ok, error);
        Assert.Equal(18, setNum);
        Assert.Equal(3, decoded.Count);
        Assert.Contains(decoded, c => c.ApiName == "Gromp");
        Assert.DoesNotContain(decoded, c => c.ApiName == "NoCodeSummon");
    }

    [Fact]
    public void Encode_CapsAtTenUniqueChampions()
    {
        var champs = Enumerable.Range(1, 13)
            .Select(i => new ChampionInfo { ApiName = $"C{i}", Name = $"C{i}", TeamPlannerCode = i })
            .ToList();

        var code = TeamPlannerCodeService.Encode(champs, 17);
        Assert.Equal(2 + 30 + "TFTSet17".Length, code.Length);
        Assert.DoesNotContain("00B", code); // 11th should be truncated
    }

    [Theory]
    [InlineData("")]
    [InlineData("0100E000000000000000000000000000TFTSet18")]
    [InlineData("02ZZZZ00000000000000000000000000TFTSet18")]
    [InlineData("0200E000TFTSet18")]
    public void TryDecode_RejectsMalformedCodes(string invalid)
    {
        var catalog = BuildCatalog(18);
        var ok = TeamPlannerCodeService.TryDecode(invalid, catalog, out _, out _, out var err);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(err));
    }
}
