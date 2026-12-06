namespace TftOverlay.Core.Storage;

public sealed class AppPaths
{
    public string BaseDirectory { get; }

    public AppPaths(string? baseDirectory = null)
    {
        BaseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TftMetaOverlay")
            : baseDirectory;
    }

    public string SettingsPath => Path.Combine(BaseDirectory, "settings.json");
    public string IconsDirectory => Path.Combine(BaseDirectory, "icons");
    public string MatchCacheDirectory => Path.Combine(BaseDirectory, "match-cache");
    public string CrashLogPath => Path.Combine(BaseDirectory, "crash.log");

    public string GetStaticCatalogPath(int setNumber) => Path.Combine(BaseDirectory, $"static-set{setNumber}.json");
    public string GetMetaSnapshotPath(int setNumber) => Path.Combine(BaseDirectory, $"meta-set{setNumber}.json");
    public string GetCustomCompsPath(int setNumber) => Path.Combine(BaseDirectory, $"custom-comps-set{setNumber}.json");
    public string GetMatchCachePath(string region, int setNumber, string matchId)
    {
        var safeRegion = string.Concat(region.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        var safeMatchId = string.Concat(matchId.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'));
        return Path.Combine(MatchCacheDirectory, safeRegion, $"set{setNumber}-{safeMatchId}.json");
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(IconsDirectory);
        Directory.CreateDirectory(MatchCacheDirectory);
    }

    public int? DetectLatestCachedSet()
    {
        if (!Directory.Exists(BaseDirectory)) return null;

        var sets = new List<int>();
        foreach (var file in Directory.EnumerateFiles(BaseDirectory, "static-set*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.StartsWith("static-set", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name["static-set".Length..], out var num) &&
                num > 0)
            {
                sets.Add(num);
            }
        }

        return sets.Count > 0 ? sets.Max() : null;
    }

    public static int ResolveTargetSetNumber(int configuredSetNumber, int? latestCachedSetNumber)
    {
        if (latestCachedSetNumber is > 0 && latestCachedSetNumber.Value > configuredSetNumber)
        {
            return latestCachedSetNumber.Value;
        }
        return configuredSetNumber > 0 ? configuredSetNumber : (latestCachedSetNumber ?? 0);
    }
}
