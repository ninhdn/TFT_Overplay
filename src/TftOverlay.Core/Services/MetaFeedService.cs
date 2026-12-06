using System.Text.Json;
using TftOverlay.Core.Models;
using TftOverlay.Core.Storage;

namespace TftOverlay.Core.Services;

public sealed class MetaFeedService
{
    public const string DefaultFeedUrl = "https://raw.githubusercontent.com/ninhdn/TFT_Overplay/main/data/meta-latest.json";

    private readonly HttpClient _http;

    public MetaFeedService(HttpClient http)
    {
        _http = http;
    }

    public static string BuildCacheBustedUrl(string feedUrl, long? timestampSeconds = null)
    {
        var trimmed = feedUrl.Trim();
        var sep = trimmed.Contains('?') ? '&' : '?';
        var ts = timestampSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return $"{trimmed}{sep}t={ts}";
    }

    public async Task<MetaSnapshot> FetchAsync(string? feedUrl, CancellationToken ct = default)
    {
        var rawUrl = string.IsNullOrWhiteSpace(feedUrl) ? DefaultFeedUrl : feedUrl.Trim();
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Địa chỉ Meta Feed không hợp lệ (cần bắt đầu bằng http:// hoặc https://).");
        }

        var requestUrl = BuildCacheBustedUrl(rawUrl);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, requestUrl);
            req.Headers.UserAgent.ParseAdd("TftMetaOverlay/1.2");
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Không tải được Meta Feed (HTTP {(int)resp.StatusCode}). Hãy kiểm tra lại đường dẫn hoặc kết nối mạng.");
            }

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var snapshot = JsonSerializer.Deserialize<MetaSnapshot>(json, JsonFileStore.DefaultOptions);
            if (snapshot is null || snapshot.SetNumber <= 0 || snapshot.Comps.Count == 0)
            {
                throw new InvalidOperationException("Dữ liệu Meta Feed trả về rỗng hoặc sai định dạng.");
            }

            return snapshot;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Lỗi tải Meta Feed: {ex.Message}", ex);
        }
    }
}
