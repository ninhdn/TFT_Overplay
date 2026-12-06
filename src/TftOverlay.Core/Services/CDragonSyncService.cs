using System.Text.Json;
using System.Text.RegularExpressions;
using TftOverlay.Core.Models;
using TftOverlay.Core.Storage;

namespace TftOverlay.Core.Services;

public sealed partial class CDragonSyncService
{
    public const string VersionsUrl = "https://ddragon.leagueoflegends.com/api/versions.json";
    public const string TeamPlannerUrl = "https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/v1/tftchampions-teamplanner.json";
    public const string ViVnCatalogUrl = "https://raw.communitydragon.org/latest/cdragon/tft/vi_vn.json";

    public static readonly string[] StandardComponentOrder =
    [
        "TFT_Item_BFSword",
        "TFT_Item_RecurveBow",
        "TFT_Item_NeedlesslyLargeRod",
        "TFT_Item_TearOfTheGoddess",
        "TFT_Item_ChainVest",
        "TFT_Item_NegatronCloak",
        "TFT_Item_GiantsBelt",
        "TFT_Item_SparringGloves",
        "TFT_Item_Spatula",
        "TFT_Item_FryingPan"
    ];

    private static readonly Dictionary<string, string> CanonicalComponents =
        StandardComponentOrder.ToDictionary(x => x, x => x, StringComparer.OrdinalIgnoreCase);

    private readonly HttpClient _http;
    private readonly AppPaths _paths;

    public CDragonSyncService(HttpClient http, AppPaths paths)
    {
        _http = http;
        _paths = paths;
    }

    public async Task<StaticCatalog> SyncAsync(
        int? preferredSetNumber = null,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(new SyncProgress("Patch", 10, "Đang kiểm tra phiên bản patch mới nhất..."));
        var versionsJson = await FetchStringWithRetryAsync(VersionsUrl, ct).ConfigureAwait(false);
        var patchVersion = ParseLatestPatchVersion(versionsJson);

        progress?.Report(new SyncProgress("TeamPlanner", 30, "Đang tải danh sách mùa và mã Team Planner..."));
        var teamPlannerJson = await FetchStringWithRetryAsync(TeamPlannerUrl, ct).ConfigureAwait(false);

        progress?.Report(new SyncProgress("Catalog", 55, "Đang tải dữ liệu tướng, tộc/hệ, trang bị tiếng Việt..."));
        using var viDoc = await FetchJsonDocumentWithRetryAsync(ViVnCatalogUrl, ct).ConfigureAwait(false);

        progress?.Report(new SyncProgress("Parse", 80, "Đang chuẩn hóa dữ liệu mùa hiện tại..."));
        var catalog = ParseCatalog(viDoc, teamPlannerJson, patchVersion, preferredSetNumber);

        _paths.EnsureDirectories();
        await JsonFileStore.SaveAtomicAsync(_paths.GetStaticCatalogPath(catalog.SetNumber), catalog, ct)
            .ConfigureAwait(false);

        progress?.Report(new SyncProgress("Done", 100, $"Đã đồng bộ Set {catalog.SetNumber} (Patch {catalog.PatchVersion})"));
        return catalog;
    }

    public static string ParseLatestPatchVersion(string versionsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(versionsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            {
                return doc.RootElement[0].GetString() ?? "latest";
            }
        }
        catch
        {
            // Fall back to latest label
        }
        return "latest";
    }

    public static StaticCatalog ParseCatalog(
        string viVnJson,
        string teamPlannerJson,
        string patchVersion,
        int? preferredSetNumber = null)
    {
        using var viDoc = JsonDocument.Parse(viVnJson);
        return ParseCatalog(viDoc, teamPlannerJson, patchVersion, preferredSetNumber);
    }

    public static StaticCatalog ParseCatalog(
        JsonDocument viDoc,
        string teamPlannerJson,
        string patchVersion,
        int? preferredSetNumber = null)
    {
        var teamPlannerBySet = ParseTeamPlanner(teamPlannerJson);
        var root = viDoc.RootElement;

        var setsWithData = new HashSet<int>();
        if (root.TryGetProperty("sets", out var setsEl) && setsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in setsEl.EnumerateObject())
            {
                if (int.TryParse(prop.Name, out var sNum))
                {
                    setsWithData.Add(sNum);
                }
            }
        }

        // Available sets: intersection of TeamPlanner sets and sets in vi_vn.json, or fallback to sets in vi_vn.json >= 10
        var availableSets = teamPlannerBySet.Keys
            .Where(setsWithData.Contains)
            .OrderByDescending(x => x)
            .ToList();

        if (availableSets.Count == 0)
        {
            availableSets = setsWithData.OrderByDescending(x => x).ToList();
        }

        if (availableSets.Count == 0)
        {
            throw new InvalidOperationException("Không tìm thấy dữ liệu mùa TFT nào trong CommunityDragon.");
        }

        var chosenSet = (preferredSetNumber is > 0 && setsWithData.Contains(preferredSetNumber.Value))
            ? preferredSetNumber.Value
            : availableSets[0];

        if (!availableSets.Contains(chosenSet))
        {
            availableSets.Insert(0, chosenSet);
            availableSets = availableSets.Distinct().OrderByDescending(x => x).ToList();
        }

        var setElement = setsEl.GetProperty(chosenSet.ToString());
        teamPlannerBySet.TryGetValue(chosenSet, out var tpMap);
        tpMap ??= new Dictionary<string, TeamPlannerEntry>(StringComparer.OrdinalIgnoreCase);

        var champions = ParseChampions(setElement, tpMap);
        var traits = ParseTraits(setElement);
        var (baseComponents, completedItems) = ParseItems(root, chosenSet);

        return new StaticCatalog
        {
            SetNumber = chosenSet,
            SetKey = $"TFTSet{chosenSet}",
            PatchVersion = patchVersion,
            SyncedAtUtc = DateTimeOffset.UtcNow,
            AvailableSets = availableSets,
            Champions = champions,
            Traits = traits,
            BaseComponents = baseComponents,
            CompletedItems = completedItems
        };
    }

    private sealed record TeamPlannerEntry(string CharacterId, int Tier, string DisplayName, int Code, string? SquareIconPath);

    private static Dictionary<int, Dictionary<string, TeamPlannerEntry>> ParseTeamPlanner(string teamPlannerJson)
    {
        var result = new Dictionary<int, Dictionary<string, TeamPlannerEntry>>();
        if (string.IsNullOrWhiteSpace(teamPlannerJson)) return result;

        using var doc = JsonDocument.Parse(teamPlannerJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;

        foreach (var setProp in doc.RootElement.EnumerateObject())
        {
            var match = SetKeyNumberRegex().Match(setProp.Name);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out var setNumber)) continue;
            if (setProp.Value.ValueKind != JsonValueKind.Array) continue;

            var map = new Dictionary<string, TeamPlannerEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in setProp.Value.EnumerateArray())
            {
                var charId = GetString(item, "character_id");
                if (string.IsNullOrWhiteSpace(charId)) continue;

                var tier = GetInt(item, "tier", 1);
                var code = GetInt(item, "team_planner_code", 0);
                var displayName = GetString(item, "display_name");
                var sqPath = GetString(item, "squareIconPath");
                map[charId] = new TeamPlannerEntry(charId, tier, displayName, code, sqPath);
            }

            result[setNumber] = map;
        }

        return result;
    }

    private static List<ChampionInfo> ParseChampions(
        JsonElement setElement,
        Dictionary<string, TeamPlannerEntry> tpMap)
    {
        var champions = new List<ChampionInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (setElement.TryGetProperty("champions", out var champsEl) && champsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in champsEl.EnumerateArray())
            {
                var apiName = GetString(c, "apiName");
                if (string.IsNullOrWhiteSpace(apiName) || !seen.Add(apiName)) continue;

                var traits = new List<string>();
                if (c.TryGetProperty("traits", out var traitsEl) && traitsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tr in traitsEl.EnumerateArray())
                    {
                        var tName = tr.GetString();
                        if (!string.IsNullOrWhiteSpace(tName)) traits.Add(tName);
                    }
                }

                var cost = GetInt(c, "cost", 0);
                var inTeamPlanner = tpMap.TryGetValue(apiName, out var tpEntry);

                // Keep champions that are either in TeamPlanner OR are real playable champions with traits and valid TFT cost
                if (!inTeamPlanner && (traits.Count == 0 || cost < 1 || cost > 10))
                {
                    continue;
                }

                var name = GetString(c, "name");
                if (string.IsNullOrWhiteSpace(name) && tpEntry != null) name = tpEntry.DisplayName;
                if (string.IsNullOrWhiteSpace(name)) name = apiName;

                var tileIcon = GetString(c, "tileIcon");
                var squareIcon = GetString(c, "squareIcon");
                var fullIcon = GetString(c, "icon");
                var iconUrl = ConvertIconUrl(tileIcon, tpEntry?.SquareIconPath)
                    is { Length: > 0 } u1 ? u1
                    : ConvertIconUrl(squareIcon, tpEntry?.SquareIconPath)
                    is { Length: > 0 } u2 ? u2
                    : ConvertIconUrl(fullIcon, tpEntry?.SquareIconPath);

                champions.Add(new ChampionInfo
                {
                    ApiName = apiName,
                    Name = name,
                    Cost = cost > 0 ? cost : (tpEntry?.Tier ?? 1),
                    Traits = traits,
                    TeamPlannerCode = tpEntry?.Code ?? 0,
                    IconUrl = iconUrl
                });
            }
        }

        return champions
            .OrderBy(c => c.Cost)
            .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<TraitInfo> ParseTraits(JsonElement setElement)
    {
        var traits = new List<TraitInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!setElement.TryGetProperty("traits", out var traitsEl) || traitsEl.ValueKind != JsonValueKind.Array)
        {
            return traits;
        }

        foreach (var tr in traitsEl.EnumerateArray())
        {
            var apiName = GetString(tr, "apiName");
            var name = GetString(tr, "name");
            if (string.IsNullOrWhiteSpace(apiName) || string.IsNullOrWhiteSpace(name) || !seen.Add(apiName))
            {
                continue;
            }

            var breakpoints = new List<TraitBreakpoint>();
            if (tr.TryGetProperty("effects", out var effectsEl) && effectsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var ef in effectsEl.EnumerateArray())
                {
                    var min = GetInt(ef, "minUnits", 0);
                    var max = GetInt(ef, "maxUnits", 0);
                    var style = GetInt(ef, "style", 1);
                    if (min > 0)
                    {
                        breakpoints.Add(new TraitBreakpoint { MinUnits = min, MaxUnits = max, Style = style });
                    }
                }
            }

            traits.Add(new TraitInfo
            {
                ApiName = apiName,
                Name = name,
                IconUrl = ConvertIconUrl(GetString(tr, "icon")),
                Breakpoints = breakpoints.OrderBy(b => b.MinUnits).ToList()
            });
        }

        return traits.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static (List<ItemInfo> BaseComponents, List<ItemInfo> CompletedItems) ParseItems(
        JsonElement root,
        int setNumber)
    {
        var baseMap = new Dictionary<string, ItemInfo>(StringComparer.OrdinalIgnoreCase);
        var completedMap = new Dictionary<string, ItemInfo>(StringComparer.OrdinalIgnoreCase);

        if (!root.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
        {
            return ([], []);
        }

        var setPrefix1 = $"TFT{setNumber}_Item_";
        var setPrefix2 = $"DA_{setNumber}_";
        var setPrefix3 = $"TFT{setNumber}_";

        foreach (var it in itemsEl.EnumerateArray())
        {
            var apiName = GetString(it, "apiName");
            if (string.IsNullOrWhiteSpace(apiName)) continue;

            var name = GetString(it, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;

            var desc = CleanDescription(GetString(it, "desc"));
            var iconUrl = ConvertIconUrl(GetString(it, "icon"));

            var compList = new List<string>();
            if (it.TryGetProperty("composition", out var compEl) && compEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in compEl.EnumerateArray())
                {
                    var raw = c.GetString();
                    if (!string.IsNullOrWhiteSpace(raw)) compList.Add(raw);
                }
            }

            if (CanonicalComponents.TryGetValue(apiName, out var canonical) && compList.Count == 0)
            {
                baseMap[canonical] = new ItemInfo
                {
                    ApiName = canonical,
                    Name = name,
                    Description = desc,
                    Composition = [],
                    IconUrl = iconUrl,
                    IsBaseComponent = true,
                    IsEmblem = false
                };
                continue;
            }

            if (compList.Count != 2) continue;

            var c1 = NormalizeComponentApiName(compList[0]);
            var c2 = NormalizeComponentApiName(compList[1]);
            if (c1 == null || c2 == null) continue;

            var isUniversal = apiName.StartsWith("TFT_Item_", StringComparison.OrdinalIgnoreCase);
            var isCurrentSet = apiName.StartsWith(setPrefix1, StringComparison.OrdinalIgnoreCase)
                || apiName.StartsWith(setPrefix2, StringComparison.OrdinalIgnoreCase)
                || apiName.StartsWith(setPrefix3, StringComparison.OrdinalIgnoreCase);

            if (!isUniversal && !isCurrentSet) continue;

            var isEmblem = apiName.Contains("Emblem", StringComparison.OrdinalIgnoreCase)
                || c1.Equals("TFT_Item_Spatula", StringComparison.OrdinalIgnoreCase)
                || c1.Equals("TFT_Item_FryingPan", StringComparison.OrdinalIgnoreCase)
                || c2.Equals("TFT_Item_Spatula", StringComparison.OrdinalIgnoreCase)
                || c2.Equals("TFT_Item_FryingPan", StringComparison.OrdinalIgnoreCase);

            completedMap[apiName] = new ItemInfo
            {
                ApiName = apiName,
                Name = name,
                Description = desc,
                Composition = [c1, c2],
                IconUrl = iconUrl,
                IsBaseComponent = false,
                IsEmblem = isEmblem
            };
        }

        var orderedBase = new List<ItemInfo>();
        foreach (var key in StandardComponentOrder)
        {
            if (baseMap.TryGetValue(key, out var item))
            {
                orderedBase.Add(item);
            }
        }

        var orderedCompleted = completedMap.Values
            .OrderBy(i => i.IsEmblem)
            .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return (orderedBase, orderedCompleted);
    }

    public static string? NormalizeComponentApiName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var trimmed = raw.Trim();
        if (trimmed.StartsWith("DA_Component_", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "TFT_Item_" + trimmed["DA_Component_".Length..];
        }

        return CanonicalComponents.TryGetValue(trimmed, out var canonical) ? canonical : null;
    }

    public static string ConvertIconUrl(string? rawPath, string? teamPlannerSquarePath = null)
    {
        if (!string.IsNullOrWhiteSpace(rawPath))
        {
            var p = rawPath.Trim().Replace('\\', '/').TrimStart('/');
            if (!p.StartsWith('{') && !p.EndsWith('}'))
            {
                var lower = p.ToLowerInvariant();
                if (lower.EndsWith(".tex", StringComparison.Ordinal))
                {
                    lower = lower[..^4] + ".png";
                }
                else if (lower.EndsWith(".dds", StringComparison.Ordinal))
                {
                    lower = lower[..^4] + ".png";
                }

                return $"https://raw.communitydragon.org/latest/game/{lower}";
            }
        }

        if (!string.IsNullOrWhiteSpace(teamPlannerSquarePath))
        {
            var tp = teamPlannerSquarePath.Trim().Replace('\\', '/');
            const string prefix = "/lol-game-data/assets/";
            if (tp.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = tp[prefix.Length..].ToLowerInvariant();
                return $"https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/{rest}";
            }
        }

        return string.Empty;
    }

    public static string CleanDescription(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var s = BreakTagRegex().Replace(raw, "\n");
        s = IconTokenRegex().Replace(s, "");
        s = HtmlTagRegex().Replace(s, "");
        s = TemplateVarRegex().Replace(s, "?");
        s = MultiSpaceRegex().Replace(s, " ");
        s = MultiNewlineRegex().Replace(s, "\n");
        return s.Trim();
    }

    private async Task<string> FetchStringWithRetryAsync(string url, CancellationToken ct)
    {
        Exception? lastEx = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd("TftMetaOverlay/1.0");
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < 3)
            {
                lastEx = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(400 * attempt), ct).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException($"Không thể tải dữ liệu từ {url}: {lastEx?.Message}", lastEx);
    }

    private async Task<JsonDocument> FetchJsonDocumentWithRetryAsync(string url, CancellationToken ct)
    {
        Exception? lastEx = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd("TftMetaOverlay/1.0");
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                return await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < 3)
            {
                lastEx = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(400 * attempt), ct).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException($"Không thể tải dữ liệu từ {url}: {lastEx?.Message}", lastEx);
    }

    private static string GetString(JsonElement el, string propName)
    {
        if (el.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static int GetInt(JsonElement el, string propName, int defaultValue = 0)
    {
        if (!el.TryGetProperty(propName, out var prop) || prop.ValueKind != JsonValueKind.Number)
        {
            return defaultValue;
        }

        if (prop.TryGetInt32(out var intVal))
        {
            return intVal;
        }

        if (prop.TryGetDouble(out var dblVal) && !double.IsNaN(dblVal) && !double.IsInfinity(dblVal))
        {
            return (int)Math.Round(dblVal);
        }

        return defaultValue;
    }

    [GeneratedRegex(@"^TFTSet(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SetKeyNumberRegex();

    [GeneratedRegex(@"<\s*br\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTagRegex();

    [GeneratedRegex(@"%i:[^%]+%")]
    private static partial Regex IconTokenRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"@[^@\s]+@")]
    private static partial Regex TemplateVarRegex();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"\n{2,}")]
    private static partial Regex MultiNewlineRegex();
}
