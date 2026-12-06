using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using TftOverlay.Core.Models;
using TftOverlay.Core.Storage;

namespace TftOverlay.Core.Services;

public sealed class IconCacheService
{
    private readonly HttpClient _http;
    private readonly AppPaths _paths;
    private readonly ConcurrentDictionary<string, Task<string?>> _inFlight = new(StringComparer.OrdinalIgnoreCase);

    public IconCacheService(HttpClient http, AppPaths paths)
    {
        _http = http;
        _paths = paths;
    }

    public string GetLocalPathForUrl(string url)
    {
        var ext = ".png";
        try
        {
            var uri = new Uri(url);
            var urlExt = Path.GetExtension(uri.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(urlExt) && urlExt.Length <= 5)
            {
                ext = urlExt.ToLowerInvariant();
            }
        }
        catch
        {
            // default .png
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(url.ToLowerInvariant()));
        var hex = Convert.ToHexString(hashBytes)[..16].ToLowerInvariant();
        return Path.Combine(_paths.IconsDirectory, $"{hex}{ext}");
    }

    public Task<string?> EnsureIconCachedAsync(string? url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Task.FromResult<string?>(null);
        }

        var localPath = GetLocalPathForUrl(url);
        if (File.Exists(localPath) && new FileInfo(localPath).Length > 0)
        {
            return Task.FromResult<string?>(localPath);
        }

        return _inFlight.GetOrAdd(url, u => DownloadInternalAsync(u, localPath, ct));
    }

    public Task PrefetchCatalogIconsAsync(
        StaticCatalog catalog,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        return PrefetchScopedIconsAsync(catalog, null, progress, ct);
    }

    public async Task PrefetchScopedIconsAsync(
        StaticCatalog catalog,
        MetaSnapshot? snapshot,
        IProgress<SyncProgress>? progress = null,
        CancellationToken ct = default)
    {
        _paths.EnsureDirectories();

        HashSet<string>? neededChamps = null;
        HashSet<string>? neededItems = null;
        if (snapshot is { Comps.Count: > 0 })
        {
            neededChamps = snapshot.Comps
                .SelectMany(c => c.Units.Select(u => u.ChampionApiName))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            neededItems = snapshot.Comps
                .SelectMany(c => c.Units.SelectMany(u => u.RecommendedItems))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var targets = new List<(string Url, Action<string> AssignLocal)>();
        foreach (var c in catalog.Champions)
        {
            if (!string.IsNullOrWhiteSpace(c.IconUrl) && (neededChamps == null || neededChamps.Contains(c.ApiName)))
            {
                targets.Add((c.IconUrl, p => c.LocalIconPath = p));
            }
        }
        foreach (var it in catalog.BaseComponents)
        {
            if (!string.IsNullOrWhiteSpace(it.IconUrl))
            {
                targets.Add((it.IconUrl, p => it.LocalIconPath = p));
            }
        }
        foreach (var it in catalog.CompletedItems)
        {
            if (!string.IsNullOrWhiteSpace(it.IconUrl) && (neededItems == null || neededItems.Contains(it.ApiName)))
            {
                targets.Add((it.IconUrl, p => it.LocalIconPath = p));
            }
        }
        if (neededChamps == null)
        {
            foreach (var tr in catalog.Traits)
            {
                if (!string.IsNullOrWhiteSpace(tr.IconUrl))
                {
                    targets.Add((tr.IconUrl, p => tr.LocalIconPath = p));
                }
            }
        }

        var total = targets.Count;
        if (total == 0) return;

        using var gate = new SemaphoreSlim(6);
        var completed = 0;

        var tasks = targets.Select(async item =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var path = await EnsureIconCachedAsync(item.Url, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    item.AssignLocal(path);
                }
            }
            finally
            {
                gate.Release();
                var done = Interlocked.Increment(ref completed);
                if (done % 15 == 0 || done == total)
                {
                    var pct = (int)(done * 100.0 / total);
                    progress?.Report(new SyncProgress("Icons", pct, $"Đang tải icon ({done}/{total})..."));
                }
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public int ClearCache()
    {
        if (!Directory.Exists(_paths.IconsDirectory)) return 0;
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(_paths.IconsDirectory))
        {
            try
            {
                File.Delete(file);
                count++;
            }
            catch
            {
                // Ignore locked files
            }
        }
        return count;
    }

    private async Task<string?> DownloadInternalAsync(string url, string localPath, CancellationToken ct)
    {
        try
        {
            _paths.EnsureDirectories();
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("TftMetaOverlay/1.0");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (bytes.Length == 0)
            {
                return null;
            }

            var tmp = $"{localPath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, localPath, overwrite: true);
            return localPath;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _inFlight.TryRemove(url, out _);
        }
    }
}
