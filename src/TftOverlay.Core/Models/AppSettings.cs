using TftOverlay.Core.Services;

namespace TftOverlay.Core.Models;

public sealed class AppSettings
{
    public string RiotApiKey { get; set; } = string.Empty;
    public string Region { get; set; } = "VN2";
    public int ActiveSetNumber { get; set; } = 0; // 0 = auto-detect latest
    public int MatchSampleSize { get; set; } = 45; // 20..200 (<= 45 fits in 1 fast burst!)
    public string MetaFeedUrl { get; set; } = MetaFeedService.DefaultFeedUrl;
    public bool AutoUpdateFeedOnStartup { get; set; } = true;
    public string HotkeyModifiers { get; set; } = "Alt";
    public string HotkeyKey { get; set; } = "T";
    public double OverlayOpacity { get; set; } = 0.94;
    public bool AlwaysOnTop { get; set; } = true;
    public bool HideOnDeactivate { get; set; } = false;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double WindowWidth { get; set; } = 430;
    public double WindowHeight { get; set; } = 760;

    public static readonly string[] SupportedRegions = ["VN2", "KR", "NA1", "EUW1", "SG2", "TW2", "JP1"];
    public static readonly string[] SupportedHotkeys = ["Alt+T", "Alt+Q", "Ctrl+Shift+T", "F9"];

    public void Clamp()
    {
        if (string.IsNullOrWhiteSpace(Region) || !SupportedRegions.Contains(Region.ToUpperInvariant()))
        {
            Region = "VN2";
        }
        else
        {
            Region = Region.ToUpperInvariant();
        }

        MatchSampleSize = Math.Clamp(MatchSampleSize, 20, 200);
        OverlayOpacity = Math.Clamp(OverlayOpacity, 0.50, 1.00);
        WindowWidth = double.IsNaN(WindowWidth) ? 430 : Math.Clamp(WindowWidth, 360, 900);
        WindowHeight = double.IsNaN(WindowHeight) ? 760 : Math.Clamp(WindowHeight, 520, 1400);
        if (WindowLeft is { } wl && (double.IsNaN(wl) || double.IsInfinity(wl))) WindowLeft = null;
        if (WindowTop is { } wt && (double.IsNaN(wt) || double.IsInfinity(wt))) WindowTop = null;
        if (ActiveSetNumber < 0) ActiveSetNumber = 0;
        if (string.IsNullOrWhiteSpace(HotkeyModifiers)) HotkeyModifiers = "Alt";
        if (string.IsNullOrWhiteSpace(HotkeyKey)) HotkeyKey = "T";
        if (string.IsNullOrWhiteSpace(MetaFeedUrl)) MetaFeedUrl = MetaFeedService.DefaultFeedUrl;
    }
}
