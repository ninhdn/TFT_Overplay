namespace TftOverlay.Core.Models;

public sealed class MetaSnapshot
{
    public int SetNumber { get; set; }
    public string PatchVersion { get; set; } = string.Empty;
    public string Region { get; set; } = "VN2";
    public int SampleMatchCount { get; set; }
    public DateTimeOffset GeneratedAtUtc { get; set; }
    public DateTimeOffset? LatestMatchUtc { get; set; }
    public string Source { get; set; } = "Starter";
    public List<MetaComp> Comps { get; set; } = [];
}

public sealed class MetaComp
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = string.Empty;
    public string Tier { get; set; } = "A"; // S, A, B, C
    public string Playstyle { get; set; } = "Fast 8"; // Fast 8, Reroll, Fast 9
    public double AvgPlacement { get; set; }
    public double Top4Rate { get; set; } // 0..100
    public double WinRate { get; set; } // 0..100
    public double PickRate { get; set; } // 0..100
    public int SampleCount { get; set; }
    public List<CompUnit> Units { get; set; } = [];
    public List<CompTraitSummary> ActiveTraits { get; set; } = [];
    public string LevelingGuide { get; set; } = string.Empty;
    public string TeamPlannerCode { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public bool IsCustom { get; set; }
    public bool IsPinned { get; set; }
}

public sealed class CompUnit
{
    public string ChampionApiName { get; set; } = string.Empty;
    public int TargetStars { get; set; } = 2; // 2 or 3
    public bool IsCarry { get; set; }
    public bool IsTank { get; set; }
    public List<string> RecommendedItems { get; set; } = [];
    public int Row { get; set; } // 0 (front) .. 3 (back)
    public int Col { get; set; } // 0 .. 6
}

public sealed class CompTraitSummary
{
    public string TraitName { get; set; } = string.Empty;
    public int Count { get; set; }
    public int ActiveMinUnits { get; set; }
    public int Style { get; set; }
}
