using System.Net;
using System.Text.Json;
using TftOverlay.Core.Models;

namespace TftOverlay.Core.Services;

public enum RiotApiErrorKind
{
    MissingApiKey,
    InvalidOrExpiredApiKey,
    RateLimited,
    NotFound,
    ServerError,
    NetworkError
}

public sealed class RiotApiException : Exception
{
    public RiotApiErrorKind Kind { get; }
    public HttpStatusCode? StatusCode { get; }

    public RiotApiException(RiotApiErrorKind kind, string message, HttpStatusCode? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
        StatusCode = statusCode;
    }
}

public sealed class RiotApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly RiotRateLimiter _rateLimiter;

    public RiotApiClient(HttpClient http, RiotRateLimiter? rateLimiter = null)
    {
        _http = http;
        _rateLimiter = rateLimiter ?? new RiotRateLimiter();
    }

    public static string GetPlatformHost(string region)
    {
        return region.Trim().ToUpperInvariant() switch
        {
            "VN2" => "vn2.api.riotgames.com",
            "KR" => "kr.api.riotgames.com",
            "NA1" => "na1.api.riotgames.com",
            "EUW1" => "euw1.api.riotgames.com",
            "SG2" => "sg2.api.riotgames.com",
            "TW2" => "tw2.api.riotgames.com",
            "JP1" => "jp1.api.riotgames.com",
            _ => throw new ArgumentException($"Khu vực không được hỗ trợ: {region}", nameof(region))
        };
    }

    public static string GetRegionalRoutingHost(string region)
    {
        return region.Trim().ToUpperInvariant() switch
        {
            "VN2" or "SG2" or "TW2" => "sea.api.riotgames.com",
            "KR" or "JP1" => "asia.api.riotgames.com",
            "NA1" => "americas.api.riotgames.com",
            "EUW1" => "europe.api.riotgames.com",
            _ => throw new ArgumentException($"Khu vực không được hỗ trợ: {region}", nameof(region))
        };
    }

    public async Task ValidateKeyAsync(string region, string apiKey, CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/status/v1/platform-data";
        await GetJsonAsync<JsonElement>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<LeagueListDto> GetChallengerLeagueAsync(string region, string apiKey, CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/league/v1/challenger?queue=RANKED_TFT";
        return await GetJsonAsync<LeagueListDto>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<LeagueListDto> GetGrandmasterLeagueAsync(string region, string apiKey, CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/league/v1/grandmaster?queue=RANKED_TFT";
        return await GetJsonAsync<LeagueListDto>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<LeagueListDto> GetMasterLeagueAsync(string region, string apiKey, CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/league/v1/master?queue=RANKED_TFT";
        return await GetJsonAsync<LeagueListDto>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<List<LeagueEntryDto>> GetLeagueEntriesByTierAsync(
        string region,
        string tier,
        string division,
        string apiKey,
        CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/league/v1/entries/{Uri.EscapeDataString(tier.ToUpperInvariant())}/{Uri.EscapeDataString(division.ToUpperInvariant())}?queue=RANKED_TFT&page=1";
        return await GetJsonAsync<List<LeagueEntryDto>>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<SummonerDto> GetSummonerByIdAsync(string region, string summonerId, string apiKey, CancellationToken ct = default)
    {
        var host = GetPlatformHost(region);
        var url = $"https://{host}/tft/summoner/v1/summoners/{Uri.EscapeDataString(summonerId)}";
        return await GetJsonAsync<SummonerDto>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<List<string>> GetMatchIdsByPuuidAsync(string region, string puuid, int count, string apiKey, CancellationToken ct = default)
    {
        var host = GetRegionalRoutingHost(region);
        var safeCount = Math.Clamp(count, 1, 20);
        var url = $"https://{host}/tft/match/v1/matches/by-puuid/{Uri.EscapeDataString(puuid)}/ids?count={safeCount}";
        return await GetJsonAsync<List<string>>(url, apiKey, ct).ConfigureAwait(false);
    }

    public async Task<MatchDto> GetMatchAsync(string region, string matchId, string apiKey, CancellationToken ct = default)
    {
        var host = GetRegionalRoutingHost(region);
        var url = $"https://{host}/tft/match/v1/matches/{Uri.EscapeDataString(matchId)}";
        return await GetJsonAsync<MatchDto>(url, apiKey, ct).ConfigureAwait(false);
    }

    private async Task<T> GetJsonAsync<T>(string url, string apiKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new RiotApiException(
                RiotApiErrorKind.MissingApiKey,
                "Chưa nhập Riot API Key. Hãy tạo key tại developer.riotgames.com rồi dán vào phần Cài đặt.");
        }

        var trimmedKey = apiKey.Trim();
        const int maxAttempts = 3;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            await _rateLimiter.WaitTurnAsync(ct).ConfigureAwait(false);

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("X-Riot-Token", trimmedKey);
                req.Headers.UserAgent.ParseAdd("TftMetaOverlay/1.0");

                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    var parsed = JsonSerializer.Deserialize<T>(body, JsonOptions);
                    if (parsed is null)
                    {
                        throw new RiotApiException(RiotApiErrorKind.ServerError, "Riot API trả về dữ liệu rỗng.", resp.StatusCode);
                    }
                    return parsed;
                }

                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    throw new RiotApiException(
                        RiotApiErrorKind.InvalidOrExpiredApiKey,
                        $"Riot API Key không hợp lệ hoặc đã hết hạn (HTTP {(int)resp.StatusCode}). Development API Key chỉ có hạn 24 giờ — hãy vào developer.riotgames.com nhấn Regenerate API Key.",
                        resp.StatusCode);
                }

                if (resp.StatusCode == HttpStatusCode.NotFound)
                {
                    throw new RiotApiException(
                        RiotApiErrorKind.NotFound,
                        "Không tìm thấy dữ liệu trên Riot API (HTTP 404).",
                        resp.StatusCode);
                }

                if (resp.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var retryAfter = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    await _rateLimiter.NotifyRetryAfterAsync(retryAfter, ct).ConfigureAwait(false);
                    if (attempt < maxAttempts)
                    {
                        await Task.Delay(retryAfter, ct).ConfigureAwait(false);
                        continue;
                    }

                    throw new RiotApiException(
                        RiotApiErrorKind.RateLimited,
                        "Vượt quá giới hạn tốc độ của Riot API (HTTP 429). Vui lòng thử lại sau ít phút.",
                        resp.StatusCode);
                }

                if ((int)resp.StatusCode >= 500)
                {
                    if (attempt < maxAttempts)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), ct).ConfigureAwait(false);
                        continue;
                    }

                    throw new RiotApiException(
                        RiotApiErrorKind.ServerError,
                        $"Máy chủ Riot API đang gặp sự cố (HTTP {(int)resp.StatusCode}).",
                        resp.StatusCode);
                }

                throw new RiotApiException(
                    RiotApiErrorKind.ServerError,
                    $"Lỗi Riot API không mong đợi (HTTP {(int)resp.StatusCode}).",
                    resp.StatusCode);
            }
            catch (RiotApiException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400 * attempt), ct).ConfigureAwait(false);
                    continue;
                }

                throw new RiotApiException(
                    RiotApiErrorKind.NetworkError,
                    $"Lỗi kết nối mạng tới Riot API: {ex.Message}",
                    null,
                    ex);
            }
        }

        throw new RiotApiException(RiotApiErrorKind.NetworkError, "Không thể kết nối tới Riot API.");
    }
}
