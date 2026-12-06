using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using TftOverlay.Core.Storage;

namespace TftOverlay.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        _instanceMutex = new Mutex(true, @"Local\TftMetaOverlay_SingleInstance_Mutex", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "TFT Meta Overlay đang chạy ở khay hệ thống (System Tray). Nhấn Alt + T để mở lại.",
                "TFT Meta Overlay",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            WriteCrashLog(ex);
        }
    }

    private static void WriteCrashLog(Exception ex)
    {
        try
        {
            var paths = new AppPaths();
            paths.EnsureDirectories();
            var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {ex}\n\n";
            File.AppendAllText(paths.CrashLogPath, line);
        }
        catch
        {
            // Never throw inside crash logger
        }
    }
}
