using System.Text.Json.Serialization;

namespace TftOverlay.Core.Models;

public sealed class LeagueListDto
{
    [JsonPropertyName("tier")]
    public string Tier { get; set; } = string.Empty;

    [JsonPropertyName("queue")]
    public string Queue { get; set; } = string.Empty;

    [JsonPropertyName("entries")]
    public List<LeagueEntryDto> Entries { get; set; } = [];
}

public sealed class LeagueEntryDto
{
    [JsonPropertyName("puuid")]
    public string? Puuid { get; set; }

    [JsonPropertyName("summonerId")]
    public string? SummonerId { get; set; }

    [JsonPropertyName("leaguePoints")]
    public int LeaguePoints { get; set; }

    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }
}

public sealed class SummonerDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("puuid")]
    public string Puuid { get; set; } = string.Empty;
}

public sealed class MatchDto
{
    [JsonPropertyName("metadata")]
    public MatchMetadataDto Metadata { get; set; } = new();

    [JsonPropertyName("info")]
    public MatchInfoDto Info { get; set; } = new();
}

public sealed class MatchMetadataDto
{
    [JsonPropertyName("match_id")]
    public string MatchId { get; set; } = string.Empty;

    [JsonPropertyName("participants")]
    public List<string> Participants { get; set; } = [];
}

public sealed class MatchInfoDto
{
    [JsonPropertyName("game_datetime")]
    public long GameDatetime { get; set; }

    [JsonPropertyName("game_version")]
    public string GameVersion { get; set; } = string.Empty;

    [JsonPropertyName("queue_id")]
    public int QueueId { get; set; }

    [JsonPropertyName("tft_set_number")]
    public int TftSetNumber { get; set; }

    [JsonPropertyName("tft_set_core_name")]
    public string TftSetCoreName { get; set; } = string.Empty;

    [JsonPropertyName("tft_game_type")]
    public string TftGameType { get; set; } = string.Empty;

    [JsonPropertyName("participants")]
    public List<ParticipantDto> Participants { get; set; } = [];
}

public sealed class ParticipantDto
{
    [JsonPropertyName("puuid")]
    public string Puuid { get; set; } = string.Empty;

    [JsonPropertyName("placement")]
    public int Placement { get; set; }

    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("units")]
    public List<UnitDto> Units { get; set; } = [];

    [JsonPropertyName("traits")]
    public List<TraitDto> Traits { get; set; } = [];
}

public sealed class UnitDto
{
    [JsonPropertyName("character_id")]
    public string CharacterId { get; set; } = string.Empty;

    [JsonPropertyName("itemNames")]
    public List<string> ItemNames { get; set; } = [];

    [JsonPropertyName("tier")]
    public int Tier { get; set; }

    [JsonPropertyName("rarity")]
    public int Rarity { get; set; }
}

public sealed class TraitDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("num_units")]
    public int NumUnits { get; set; }

    [JsonPropertyName("tier_current")]
    public int TierCurrent { get; set; }

    [JsonPropertyName("style")]
    public int Style { get; set; }
}
