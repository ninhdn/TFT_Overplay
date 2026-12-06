using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TftOverlay.Core.Services;

namespace TftOverlay.App.Helpers;

public static class BitmapCacheHelper
{
    private static readonly ConcurrentDictionary<string, ImageSource?> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? LoadFromLocalPath(string? path, int decodeWidth = 64)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var cacheKey = $"{path}|{decodeWidth}";
        if (MemoryCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();

            if (MemoryCache.Count > 500)
            {
                MemoryCache.Clear();
            }

            MemoryCache[cacheKey] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<ImageSource?> GetOrFetchAsync(
        string? localPath,
        string? iconUrl,
        IconCacheService? iconCache,
        int decodeWidth = 64,
        CancellationToken ct = default)
    {
        var immediate = LoadFromLocalPath(localPath, decodeWidth);
        if (immediate != null) return immediate;

        if (iconCache == null || string.IsNullOrWhiteSpace(iconUrl))
        {
            return null;
        }

        var fetchedPath = await iconCache.EnsureIconCachedAsync(iconUrl, ct).ConfigureAwait(false);
        return LoadFromLocalPath(fetchedPath, decodeWidth);
    }

    public static void ClearMemoryCache()
    {
        MemoryCache.Clear();
    }
}
