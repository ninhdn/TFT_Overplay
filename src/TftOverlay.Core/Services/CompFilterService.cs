using System.Globalization;
using System.Text;
using TftOverlay.Core.Models;

namespace TftOverlay.Core.Services;

public enum CompSortMode
{
    TierAndPlacement,
    Top4Rate,
    WinRate,
    PickRate
}

public sealed class CompFilterCriteria
{
    public string SearchText { get; set; } = string.Empty;
    public string Playstyle { get; set; } = "Tất cả"; // Tất cả, Fast 8, Reroll, Fast 9, Bài tủ
    public HashSet<string> SelectedChampionApis { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> SelectedComponentApis { get; } = [];
    public CompSortMode SortMode { get; set; } = CompSortMode.TierAndPlacement;
}

public static class CompFilterService
{
    public static string NormalizeVietnamese(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        var replaced = input
            .Replace('đ', 'd')
            .Replace('Đ', 'D');

        var decomposed = replaced.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    public static List<MetaComp> FilterAndSort(
        IEnumerable<MetaComp> comps,
        StaticCatalog catalog,
        CompFilterCriteria criteria)
    {
        var champByApi = catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var itemByApi = catalog.CompletedItems.ToDictionary(i => i.ApiName, i => i, StringComparer.OrdinalIgnoreCase);

        var normalizedQuery = NormalizeVietnamese(criteria.SearchText);

        var filtered = comps.Where(comp =>
        {
            // Playstyle / Custom filter
            if (!string.IsNullOrWhiteSpace(criteria.Playstyle) &&
                !criteria.Playstyle.Equals("Tất cả", StringComparison.OrdinalIgnoreCase))
            {
                if (criteria.Playstyle.Equals("Bài tủ", StringComparison.OrdinalIgnoreCase))
                {
                    if (!comp.IsCustom && !comp.IsPinned) return false;
                }
                else if (!comp.Playstyle.Equals(criteria.Playstyle, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            // Champion filter (AND semantics: comp must contain all selected champions)
            if (criteria.SelectedChampionApis.Count > 0)
            {
                var compUnitApis = comp.Units.Select(u => u.ChampionApiName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!criteria.SelectedChampionApis.All(compUnitApis.Contains))
                {
                    return false;
                }
            }

            // Component filter: comp must have recommended items whose recipe can use selected components
            if (criteria.SelectedComponentApis.Count > 0)
            {
                var compComponents = new List<string>();
                foreach (var unit in comp.Units)
                {
                    foreach (var recItemApi in unit.RecommendedItems)
                    {
                        if (itemByApi.TryGetValue(recItemApi, out var itemInfo))
                        {
                            compComponents.AddRange(itemInfo.Composition);
                        }
                    }
                }

                if (!ContainsAllComponents(compComponents, criteria.SelectedComponentApis))
                {
                    return false;
                }
            }

            // Text search (Vietnamese accent-insensitive across comp name, playstyle, traits, champion names)
            if (!string.IsNullOrEmpty(normalizedQuery))
            {
                var hit = NormalizeVietnamese(comp.Name).Contains(normalizedQuery, StringComparison.Ordinal)
                    || NormalizeVietnamese(comp.Playstyle).Contains(normalizedQuery, StringComparison.Ordinal)
                    || comp.ActiveTraits.Any(t => NormalizeVietnamese(t.TraitName).Contains(normalizedQuery, StringComparison.Ordinal))
                    || comp.Units.Any(u =>
                        champByApi.TryGetValue(u.ChampionApiName, out var ch) &&
                        NormalizeVietnamese(ch.Name).Contains(normalizedQuery, StringComparison.Ordinal));

                if (!hit) return false;
            }

            return true;
        });

        var sorted = criteria.SortMode switch
        {
            CompSortMode.Top4Rate => filtered
                .OrderByDescending(c => c.IsPinned)
                .ThenByDescending(c => c.Top4Rate)
                .ThenBy(c => c.AvgPlacement),
            CompSortMode.WinRate => filtered
                .OrderByDescending(c => c.IsPinned)
                .ThenByDescending(c => c.WinRate)
                .ThenBy(c => c.AvgPlacement),
            CompSortMode.PickRate => filtered
                .OrderByDescending(c => c.IsPinned)
                .ThenByDescending(c => c.PickRate)
                .ThenBy(c => c.AvgPlacement),
            _ => filtered
                .OrderByDescending(c => c.IsPinned)
                .ThenBy(c => TierRank(c.Tier))
                .ThenBy(c => c.AvgPlacement)
                .ThenByDescending(c => c.Top4Rate)
        };

        return sorted.ToList();
    }

    private static bool ContainsAllComponents(List<string> availableComponents, List<string> requiredComponents)
    {
        var remaining = new List<string>(availableComponents);
        foreach (var req in requiredComponents)
        {
            var idx = remaining.FindIndex(c => c.Equals(req, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return false;
            remaining.RemoveAt(idx);
        }
        return true;
    }

    private static int TierRank(string tier) => tier switch
    {
        "S" => 0,
        "A" => 1,
        "B" => 2,
        _ => 3
    };
}
