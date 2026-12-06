using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TftOverlay.App.Native;
using TftOverlay.App.ViewModels;
using TftOverlay.Core.Models;

namespace TftOverlay.App;

public partial class MainWindow : Window
{
    private const int ToggleHotkeyId = 9001;

    private readonly OverlayAppState _state = new();
    private TrayIconManager? _tray;
    private HwndSource? _hwndSource;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private readonly DispatcherTimer _saveDebounceTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool _suppressOpacitySlider;
    private bool _isExiting;
    private bool _isFeedRefreshing;

    public MainWindow()
    {
        InitializeComponent();

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBanner.Visibility = Visibility.Collapsed;
        };

        _saveDebounceTimer.Tick += async (_, _) =>
        {
            _saveDebounceTimer.Stop();
            await _state.SettingsStore.SaveAsync(_state.Settings);
        };

        MetaView.ToastRequested += ShowToast;
        MetaView.SyncPatchRequested += async () =>
        {
            TabSettings.IsChecked = true;
            await SettingsTabView.TriggerPatchSyncAsync();
        };

        ItemsView.CompSelected += comp =>
        {
            TabMeta.IsChecked = true;
            MetaView.OpenCompDetail(comp);
        };

        SettingsTabView.ToastRequested += ShowToast;
        SettingsTabView.DataUpdated += () =>
        {
            UpdatePatchBadge();
            MetaView.RefreshData();
            ItemsView.RefreshData();
        };
        SettingsTabView.OverlaySettingsChanged += ApplyOverlaySettings;

        Loaded += MainWindow_Loaded;
        Deactivated += MainWindow_Deactivated;
        LocationChanged += (_, _) => SaveWindowGeometryDebounced();
        SizeChanged += (_, _) => SaveWindowGeometryDebounced();
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
        Win32Interop.HideFromAltTab(this);

        await _state.InitializeFromDiskAsync();

        Width = _state.Settings.WindowWidth;
        Height = _state.Settings.WindowHeight;
        Left = _state.Settings.WindowLeft ?? double.NaN;
        Top = _state.Settings.WindowTop ?? double.NaN;
        Win32Interop.ClampWindowToWorkArea(this);

        _tray = new TrayIconManager(handle, GetHotkeyLabel());
        _tray.ToggleOverlayRequested += () => Dispatcher.Invoke(ToggleVisibility);
        _tray.SyncPatchRequested += () => Dispatcher.Invoke(async () =>
        {
            ShowAndFocus();
            TabSettings.IsChecked = true;
            await SettingsTabView.TriggerPatchSyncAsync();
        });
        _tray.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        ApplyOverlaySettings();

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver != null)
        {
            VersionBadgeText.Text = $"v{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
        }

        MetaView.BindState(_state);
        ItemsView.BindState(_state);
        SettingsTabView.BindState(_state);
        UpdatePatchBadge();

        // First-run convenience: sync live catalog + try Meta Feed (<1s)
        if (_state.Catalog.SetNumber <= 0)
        {
            ShowToast("Đang đồng bộ dữ liệu Patch & Meta mới nhất...");
            await SettingsTabView.TriggerPatchSyncAsync();
            await RefreshFeedSilentAsync(showSuccessToast: true);
        }
        else if (_state.ShouldAutoRefreshFeed())
        {
            _ = RefreshFeedSilentAsync(showSuccessToast: false);
        }
    }

    private async Task RefreshFeedSilentAsync(bool showSuccessToast)
    {
        if (_isFeedRefreshing) return;
        _isFeedRefreshing = true;
        QuickFeedRefreshBtn.IsEnabled = false;
        try
        {
            await _state.PullMetaFeedAsync();
            UpdatePatchBadge();
            MetaView.RefreshData();
            ItemsView.RefreshData();
            SettingsTabView.RefreshCatalogStatus();
            if (showSuccessToast)
            {
                ShowToast($"Đã cập nhật Set {_state.Snapshot.SetNumber} ({_state.Snapshot.Comps.Count} bài) từ Meta Feed!");
            }
        }
        catch (Exception ex)
        {
            if (showSuccessToast)
            {
                ShowToast(ex.Message);
            }
        }
        finally
        {
            _isFeedRefreshing = false;
            QuickFeedRefreshBtn.IsEnabled = true;
        }
    }

    private async void QuickFeedRefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowToast("Đang tải Meta Feed mới nhất...");
        await RefreshFeedSilentAsync(showSuccessToast: true);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WmHotKey && wParam.ToInt32() == ToggleHotkeyId)
        {
            ToggleVisibility();
            handled = true;
        }
        else if (_tray?.HandleWindowMessage(msg, lParam) == true)
        {
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void ToggleVisibility()
    {
        if (IsVisible)
        {
            Hide();
            GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        }
        else
        {
            ShowAndFocus();
        }
    }

    private void ShowAndFocus()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Win32Interop.ClampWindowToWorkArea(this);
        Activate();
    }

    private void ApplyOverlaySettings()
    {
        Topmost = _state.Settings.AlwaysOnTop;
        Win32Interop.SetWindowOpacity(this, _state.Settings.OverlayOpacity);

        _suppressOpacitySlider = true;
        QuickOpacitySlider.Value = _state.Settings.OverlayOpacity;
        _suppressOpacitySlider = false;

        PinTopmostBtn.Foreground = _state.Settings.AlwaysOnTop
            ? (Brush)FindResource("AccentGoldBrush")
            : (Brush)FindResource("TextMutedBrush");

        var hkLabel = GetHotkeyLabel();
        var ok = Win32Interop.TryRegisterGlobalHotkey(this, ToggleHotkeyId, hkLabel);
        _tray?.UpdateHotkeyLabel(hkLabel);
        if (!ok && IsLoaded)
        {
            ShowToast($"Không đăng ký được phím tắt {hkLabel} (có thể bị app khác chiếm).");
        }
    }

    private string GetHotkeyLabel()
    {
        if (_state.Settings.HotkeyModifiers.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            return _state.Settings.HotkeyKey;
        }
        return $"{_state.Settings.HotkeyModifiers}+{_state.Settings.HotkeyKey}";
    }

    private void UpdatePatchBadge()
    {
        PatchBadgeText.Text = _state.Catalog.SetNumber > 0
            ? $"Set {_state.Catalog.SetNumber} • {_state.Catalog.PatchVersion}"
            : "Chưa đồng bộ";
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void NavTab_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        MetaView.Visibility = TabMeta.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ItemsView.Visibility = TabItems.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsTabView.Visibility = TabSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (TabItems.IsChecked == true)
        {
            ItemsView.EnsureRendered();
        }
        else if (TabSettings.IsChecked == true)
        {
            SettingsTabView.RefreshMemoryStat();
        }
    }

    private void QuickOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _suppressOpacitySlider) return;
        _state.Settings.OverlayOpacity = QuickOpacitySlider.Value;
        Win32Interop.SetWindowOpacity(this, _state.Settings.OverlayOpacity);
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private async void PinTopmostBtn_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.AlwaysOnTop = !_state.Settings.AlwaysOnTop;
        ApplyOverlaySettings();
        await _state.SettingsStore.SaveAsync(_state.Settings);
        ShowToast(_state.Settings.AlwaysOnTop ? "Đã bật luôn nổi trên game." : "Đã tắt luôn nổi.");
    }

    private void MinimizeToTrayBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _tray?.ShowBalloon("TFT Meta Overlay", $"Đã thu gọn. Nhấn {GetHotkeyLabel()} để mở lại.");
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        ExitApplication();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        Close();
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        if (_state.Settings.HideOnDeactivate && IsVisible && OwnedWindows.Count == 0)
        {
            Hide();
        }
    }

    private void SaveWindowGeometryDebounced()
    {
        if (!IsLoaded || !IsVisible) return;
        if (!double.IsNaN(Left) && !double.IsInfinity(Left)) _state.Settings.WindowLeft = Left;
        if (!double.IsNaN(Top) && !double.IsInfinity(Top)) _state.Settings.WindowTop = Top;
        _state.Settings.WindowWidth = Width;
        _state.Settings.WindowHeight = Height;
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isExiting)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        if (!double.IsNaN(Left) && !double.IsInfinity(Left)) _state.Settings.WindowLeft = Left;
        if (!double.IsNaN(Top) && !double.IsInfinity(Top)) _state.Settings.WindowTop = Top;
        _state.Settings.WindowWidth = Width;
        _state.Settings.WindowHeight = Height;
        _state.SettingsStore.Save(_state.Settings);

        Win32Interop.UnregisterGlobalHotkey(this, ToggleHotkeyId);
        _hwndSource?.RemoveHook(WndProc);
        _tray?.Dispose();
        _state.Dispose();
    }
}
