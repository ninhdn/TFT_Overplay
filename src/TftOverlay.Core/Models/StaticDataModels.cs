namespace TftOverlay.Core.Models;

public sealed class StaticCatalog
{
    public int SetNumber { get; set; }
    public string SetKey { get; set; } = string.Empty;
    public string PatchVersion { get; set; } = string.Empty;
    public DateTimeOffset SyncedAtUtc { get; set; }
    public List<int> AvailableSets { get; set; } = [];
    public List<ChampionInfo> Champions { get; set; } = [];
    public List<TraitInfo> Traits { get; set; } = [];
    public List<ItemInfo> BaseComponents { get; set; } = [];
    public List<ItemInfo> CompletedItems { get; set; } = [];
}

public sealed class ChampionInfo
{
    public string ApiName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Cost { get; set; }
    public List<string> Traits { get; set; } = [];
    public int TeamPlannerCode { get; set; }
    public string IconUrl { get; set; } = string.Empty;
    public string LocalIconPath { get; set; } = string.Empty;
}

public sealed class TraitInfo
{
    public string ApiName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string IconUrl { get; set; } = string.Empty;
    public string LocalIconPath { get; set; } = string.Empty;
    public List<TraitBreakpoint> Breakpoints { get; set; } = [];
}

public sealed class TraitBreakpoint
{
    public int MinUnits { get; set; }
    public int MaxUnits { get; set; }
    public int Style { get; set; }
}

public sealed class ItemInfo
{
    public string ApiName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Composition { get; set; } = [];
    public string IconUrl { get; set; } = string.Empty;
    public string LocalIconPath { get; set; } = string.Empty;
    public bool IsBaseComponent { get; set; }
    public bool IsEmblem { get; set; }
}

public sealed record SyncProgress(string Stage, int Percent, string Message);
