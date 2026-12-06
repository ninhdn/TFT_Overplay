using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TftOverlay.Core.Models;

namespace TftOverlay.Core.Services;

public static partial class TeamPlannerCodeService
{
    public const int MaxSlots = 10;

    public static string Encode(IEnumerable<ChampionInfo> champions, int setNumber)
    {
        var codes = champions
            .Where(c => c.TeamPlannerCode > 0)
            .Select(c => c.TeamPlannerCode)
            .Distinct()
            .Take(MaxSlots)
            .ToList();

        if (codes.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(2 + MaxSlots * 3 + 10);
        sb.Append("02");
        for (var i = 0; i < MaxSlots; i++)
        {
            var code = i < codes.Count ? codes[i] : 0;
            sb.Append(code.ToString("X3", CultureInfo.InvariantCulture));
        }

        sb.Append($"TFTSet{setNumber}");
        return sb.ToString();
    }

    public static string Encode(IEnumerable<CompUnit> units, StaticCatalog catalog)
    {
        var byApi = catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var champs = new List<ChampionInfo>();
        foreach (var u in units)
        {
            if (byApi.TryGetValue(u.ChampionApiName, out var info))
            {
                champs.Add(info);
            }
        }

        return Encode(champs, catalog.SetNumber);
    }

    public static bool TryDecode(
        string? rawCode,
        StaticCatalog catalog,
        out List<ChampionInfo> champions,
        out int setNumber,
        out string error)
    {
        champions = [];
        setNumber = 0;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawCode))
        {
            error = "Mã Team Planner đang trống.";
            return false;
        }

        var trimmed = rawCode.Trim();
        var match = TeamCodeRegex().Match(trimmed);
        if (!match.Success)
        {
            error = "Định dạng mã Team Planner không hợp lệ (cần dạng 02 + 30 ký tự hex + TFTSetN).";
            return false;
        }

        var body = match.Groups[1].Value;
        if (!int.TryParse(match.Groups[2].Value, out setNumber))
        {
            error = "Không đọc được số mùa (TFTSetN) từ mã Team Planner.";
            return false;
        }

        var byCode = catalog.Champions
            .Where(c => c.TeamPlannerCode > 0)
            .GroupBy(c => c.TeamPlannerCode)
            .ToDictionary(g => g.Key, g => g.First());

        var seen = new HashSet<int>();
        for (var i = 0; i < MaxSlots; i++)
        {
            var chunk = body.Substring(i * 3, 3);
            if (!int.TryParse(chunk, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
            {
                error = $"Mã slot thứ {i + 1} không phải hex hợp lệ.";
                return false;
            }

            if (code == 0 || !seen.Add(code)) continue;

            if (byCode.TryGetValue(code, out var champ))
            {
                champions.Add(champ);
            }
        }

        if (champions.Count == 0)
        {
            error = $"Không tìm thấy tướng nào của Set {catalog.SetNumber} khớp với mã này.";
            return false;
        }

        return true;
    }

    [GeneratedRegex(@"^02([0-9A-Fa-f]{30})TFTSet(\d+)$")]
    private static partial Regex TeamCodeRegex();
}
