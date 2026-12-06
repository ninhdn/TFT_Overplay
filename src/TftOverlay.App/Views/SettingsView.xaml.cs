using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TftOverlay.App.Helpers;
using TftOverlay.App.ViewModels;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.App.Views;

public partial class SettingsView : UserControl
{
    private OverlayAppState? _state;
    private CancellationTokenSource? _activeCts;
    private readonly DispatcherTimer _saveDebounceTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool _suppressUiEvents;
    private bool _syncingKeyBoxes;

    public event Action? DataUpdated;
    public event Action? OverlaySettingsChanged;
    public event Action<string>? ToastRequested;

    public SettingsView()
    {
        InitializeComponent();
        _saveDebounceTimer.Tick += async (_, _) =>
        {
            _saveDebounceTimer.Stop();
            await SaveCurrentSettingsAsync();
        };
    }

    public void BindState(OverlayAppState state)
    {
        _state = state;
        _suppressUiEvents = true;

        RegionCombo.ItemsSource = AppSettings.SupportedRegions;
        RegionCombo.SelectedItem = state.Settings.Region;

        HotkeyCombo.ItemsSource = AppSettings.SupportedHotkeys;
        var currentHk = $"{state.Settings.HotkeyModifiers}+{state.Settings.HotkeyKey}";
        if (state.Settings.HotkeyKey.Equals("F9", StringComparison.OrdinalIgnoreCase) &&
            state.Settings.HotkeyModifiers.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            currentHk = "F9";
        }
        HotkeyCombo.SelectedItem = AppSettings.SupportedHotkeys.Contains(currentHk) ? currentHk : "Alt+T";

        SampleSlider.Value = state.Settings.MatchSampleSize;
        SampleCountLabel.Text = $"Số trận: {state.Settings.MatchSampleSize}";

        OpacitySlider.Value = state.Settings.OverlayOpacity;
        OpacityLabel.Text = $"Độ đậm cửa sổ: {(int)Math.Round(state.Settings.OverlayOpacity * 100)}%";

        AlwaysOnTopCheck.IsChecked = state.Settings.AlwaysOnTop;
        HideOnDeactivateCheck.IsChecked = state.Settings.HideOnDeactivate;

        FeedUrlBox.Text = state.Settings.MetaFeedUrl;
        AutoUpdateFeedCheck.IsChecked = state.Settings.AutoUpdateFeedOnStartup;

        _syncingKeyBoxes = true;
        ApiKeyPasswordBox.Password = state.Settings.RiotApiKey;
        ApiKeyTextBox.Text = state.Settings.RiotApiKey;
        _syncingKeyBoxes = false;

        RefreshCatalogStatus();
        RefreshMemoryStat();
        _suppressUiEvents = false;
    }

    public void RefreshCatalogStatus()
    {
        if (_state == null) return;

        var sets = _state.Catalog.AvailableSets.Count > 0
            ? _state.Catalog.AvailableSets
            : (_state.Catalog.SetNumber > 0 ? [_state.Catalog.SetNumber] : new List<int> { 19, 18 });

        var comboItems = new List<ComboItem> { new(0, "Mới nhất (Tự động)") };
        comboItems.AddRange(sets.Select(s => new ComboItem(s, $"Set {s}")));

        _suppressUiEvents = true;
        SetCombo.ItemsSource = comboItems;
        SetCombo.DisplayMemberPath = "Label";
        SetCombo.SelectedValuePath = "Value";
        SetCombo.SelectedValue = 0;
        _suppressUiEvents = false;

        if (_state.Catalog.SetNumber > 0)
        {
            CatalogStatusText.Text =
                $"Đang dùng Set {_state.Catalog.SetNumber} • Patch {_state.Catalog.PatchVersion} • " +
                $"{_state.Catalog.Champions.Count} tướng • {_state.Catalog.CompletedItems.Count} đồ hoàn chỉnh. " +
                $"Đồng bộ lúc {_state.Catalog.SyncedAtUtc.ToLocalTime():HH:mm dd/MM}.";
        }
        else
        {
            CatalogStatusText.Text = "Chưa có dữ liệu Set cục bộ. Nhấn \"Đồng bộ Patch\" để tải từ CommunityDragon.";
        }
    }

    public void RefreshMemoryStat()
    {
        try
        {
            using var proc = Process.GetCurrentProcess();
            var mb = proc.WorkingSet64 / (1024.0 * 1024.0);
            MemoryText.Text = $"RAM hiện tại: {mb:0.0} MB";
        }
        catch
        {
            MemoryText.Text = "RAM hiện tại: -- MB";
        }
    }

    public async Task TriggerPatchSyncAsync()
    {
        if (_state == null || _activeCts != null) return;

        int? selectedSet = SetCombo.SelectedValue is int s && s > 0 ? s : 0;
        await RunBusyTaskAsync(async (progress, ct) =>
        {
            await _state.SyncCDragonAsync(selectedSet, progress, ct);
            Dispatcher.Invoke(() =>
            {
                RefreshCatalogStatus();
                RefreshMemoryStat();
                DataUpdated?.Invoke();
                ToastRequested?.Invoke($"Đã đồng bộ Set {_state.Catalog.SetNumber} ({_state.Catalog.PatchVersion})");
            });
        });
    }

    private async void FetchFeedBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _activeCts != null) return;

        await SaveCurrentSettingsAsync();
        await RunBusyTaskAsync(async (progress, ct) =>
        {
            await _state.PullMetaFeedAsync(progress, ct);
            Dispatcher.Invoke(() =>
            {
                RefreshCatalogStatus();
                RefreshMemoryStat();
                DataUpdated?.Invoke();
                ToastRequested?.Invoke($"Đã tải {_state.Snapshot.Comps.Count} đội hình Set {_state.Snapshot.SetNumber} từ Meta Feed!");
            });
        });
    }

    private async void SyncPatchBtn_Click(object sender, RoutedEventArgs e)
    {
        await TriggerPatchSyncAsync();
    }

    private async void TestKeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _activeCts != null) return;

        await SaveCurrentSettingsAsync();
        await RunBusyTaskAsync(async (progress, ct) =>
        {
            progress.Report(new SyncProgress("TestKey", 40, $"Đang kiểm tra Riot API Key trên server {_state.Settings.Region}..."));
            await _state.RiotApi.ValidateKeyAsync(_state.Settings.Region, _state.Settings.RiotApiKey, ct);
            progress.Report(new SyncProgress("Done", 100, $"Key hợp lệ trên {_state.Settings.Region}! Bạn có thể bấm Cập nhật Meta ngay."));
            Dispatcher.Invoke(() => ToastRequested?.Invoke("Riot API Key hợp lệ!"));
        });
    }

    private async void CrawlMetaBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _activeCts != null) return;

        await SaveCurrentSettingsAsync();
        await RunBusyTaskAsync(async (progress, ct) =>
        {
            await _state.CrawlRiotMetaAsync(progress, ct);
            Dispatcher.Invoke(() =>
            {
                RefreshCatalogStatus();
                RefreshMemoryStat();
                DataUpdated?.Invoke();
                ToastRequested?.Invoke($"Đã cập nhật {_state.Snapshot.Comps.Count} đội hình Set {_state.Catalog.SetNumber} từ {_state.Settings.Region}");
            });
        });
    }

    private void CancelTaskBtn_Click(object sender, RoutedEventArgs e)
    {
        _activeCts?.Cancel();
        TaskStatusText.Text = "Đang hủy tác vụ...";
    }

    private async Task RunBusyTaskAsync(Func<IProgress<SyncProgress>, CancellationToken, Task> action)
    {
        _activeCts = new CancellationTokenSource();
        SetBusy(true);
        TaskProgressBar.Value = 0;

        var progress = new Progress<SyncProgress>(p =>
        {
            TaskProgressBar.Value = p.Percent;
            TaskStatusText.Text = p.Message;
        });

        try
        {
            await action(progress, _activeCts.Token);
        }
        catch (OperationCanceledException)
        {
            TaskStatusText.Text = "Đã hủy theo yêu cầu.";
        }
        catch (RiotApiException ex)
        {
            TaskStatusText.Text = ex.Message;
        }
        catch (Exception ex)
        {
            TaskStatusText.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _activeCts.Dispose();
            _activeCts = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        FetchFeedBtn.IsEnabled = !busy;
        SyncPatchBtn.IsEnabled = !busy;
        TestKeyBtn.IsEnabled = !busy;
        CrawlMetaBtn.IsEnabled = !busy;
        SetCombo.IsEnabled = !busy;
        CancelTaskBtn.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        TaskProgressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleShowKeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ApiKeyTextBox.Visibility == Visibility.Collapsed)
        {
            ApiKeyTextBox.Text = ApiKeyPasswordBox.Password;
            ApiKeyPasswordBox.Visibility = Visibility.Collapsed;
            ApiKeyTextBox.Visibility = Visibility.Visible;
            ToggleShowKeyBtn.Content = "Ẩn";
        }
        else
        {
            ApiKeyPasswordBox.Password = ApiKeyTextBox.Text;
            ApiKeyTextBox.Visibility = Visibility.Collapsed;
            ApiKeyPasswordBox.Visibility = Visibility.Visible;
            ToggleShowKeyBtn.Content = "Hiện";
        }
    }

    private void ApiKeyBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _syncingKeyBoxes || _state == null) return;
        _syncingKeyBoxes = true;
        ApiKeyTextBox.Text = ApiKeyPasswordBox.Password;
        _syncingKeyBoxes = false;
        _state.Settings.RiotApiKey = ApiKeyPasswordBox.Password.Trim();
        ScheduleDebouncedSave();
    }

    private void ApiKeyTextBox_Changed(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents || _syncingKeyBoxes || _state == null) return;
        _syncingKeyBoxes = true;
        ApiKeyPasswordBox.Password = ApiKeyTextBox.Text;
        _syncingKeyBoxes = false;
        _state.Settings.RiotApiKey = ApiKeyTextBox.Text.Trim();
        ScheduleDebouncedSave();
    }

    private async void RegionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        if (RegionCombo.SelectedItem is string region)
        {
            _state.Settings.Region = region;
            await SaveCurrentSettingsAsync();
        }
    }

    private void SampleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || _state == null) return;
        var val = (int)SampleSlider.Value;
        SampleCountLabel.Text = $"Số trận: {val}";
        _state.Settings.MatchSampleSize = val;
        ScheduleDebouncedSave();
    }

    private async void HotkeyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        if (HotkeyCombo.SelectedItem is string hk)
        {
            if (hk.Contains('+'))
            {
                var idx = hk.LastIndexOf('+');
                _state.Settings.HotkeyModifiers = hk[..idx];
                _state.Settings.HotkeyKey = hk[(idx + 1)..];
            }
            else
            {
                _state.Settings.HotkeyModifiers = "None";
                _state.Settings.HotkeyKey = hk;
            }

            await SaveCurrentSettingsAsync();
            OverlaySettingsChanged?.Invoke();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || _state == null) return;
        _state.Settings.OverlayOpacity = OpacitySlider.Value;
        OpacityLabel.Text = $"Độ đậm cửa sổ: {(int)Math.Round(OpacitySlider.Value * 100)}%";
        OverlaySettingsChanged?.Invoke();
        ScheduleDebouncedSave();
    }

    private void FeedUrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        _state.Settings.MetaFeedUrl = FeedUrlBox.Text.Trim();
        ScheduleDebouncedSave();
    }

    private async void AutoUpdateFeedCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        _state.Settings.AutoUpdateFeedOnStartup = AutoUpdateFeedCheck.IsChecked == true;
        await SaveCurrentSettingsAsync();
    }

    private void ScheduleDebouncedSave()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private async void AlwaysOnTopCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        _state.Settings.AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true;
        OverlaySettingsChanged?.Invoke();
        await SaveCurrentSettingsAsync();
    }

    private async void HideOnDeactivateCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _state == null) return;
        _state.Settings.HideOnDeactivate = HideOnDeactivateCheck.IsChecked == true;
        OverlaySettingsChanged?.Invoke();
        await SaveCurrentSettingsAsync();
    }

    private void ClearCacheBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null) return;
        BitmapCacheHelper.ClearMemoryCache();
        var deleted = _state.IconCache.ClearCache();
        RefreshMemoryStat();
        ToastRequested?.Invoke($"Đã xóa {deleted} file icon cache.");
    }

    private Task SaveCurrentSettingsAsync()
    {
        return _state == null ? Task.CompletedTask : _state.SettingsStore.SaveAsync(_state.Settings);
    }

    private sealed record ComboItem(int Value, string Label);
}
