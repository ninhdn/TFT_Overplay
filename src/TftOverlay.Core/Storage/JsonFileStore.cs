using System.Text.Json;
using System.Text.Json.Serialization;

namespace TftOverlay.Core.Storage;

public static class JsonFileStore
{
    public static readonly JsonSerializerOptions DefaultOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static T LoadOrDefault<T>(string path, Func<T> defaultFactory)
    {
        try
        {
            if (!File.Exists(path))
            {
                return defaultFactory();
            }

            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return defaultFactory();
            }

            var parsed = JsonSerializer.Deserialize<T>(json, DefaultOptions);
            return parsed ?? defaultFactory();
        }
        catch
        {
            return defaultFactory();
        }
    }

    public static async Task<T> LoadOrDefaultAsync<T>(string path, Func<T> defaultFactory, CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(path))
            {
                return defaultFactory();
            }

            var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
            {
                return defaultFactory();
            }

            var parsed = JsonSerializer.Deserialize<T>(json, DefaultOptions);
            return parsed ?? defaultFactory();
        }
        catch
        {
            return defaultFactory();
        }
    }

    public static void SaveAtomic<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(value, DefaultOptions);
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, path, overwrite: true);
    }

    public static async Task SaveAtomicAsync<T>(string path, T value, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(value, DefaultOptions);
        await File.WriteAllTextAsync(tmpPath, json, ct).ConfigureAwait(false);
        File.Move(tmpPath, path, overwrite: true);
    }
}
