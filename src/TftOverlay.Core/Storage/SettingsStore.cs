using TftOverlay.Core.Models;

namespace TftOverlay.Core.Storage;

public sealed class SettingsStore
{
    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
    }

    public AppSettings Load()
    {
        var settings = JsonFileStore.LoadOrDefault(_paths.SettingsPath, static () => new AppSettings());
        settings.Clamp();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        settings.Clamp();
        _paths.EnsureDirectories();
        JsonFileStore.SaveAtomic(_paths.SettingsPath, settings);
    }

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        var settings = await JsonFileStore.LoadOrDefaultAsync(_paths.SettingsPath, static () => new AppSettings(), ct)
            .ConfigureAwait(false);
        settings.Clamp();
        return settings;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        settings.Clamp();
        _paths.EnsureDirectories();
        await JsonFileStore.SaveAtomicAsync(_paths.SettingsPath, settings, ct).ConfigureAwait(false);
    }
}
