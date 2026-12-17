using FM27YouthRadar.Core.Localization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App;

/// <summary>
/// Program start: only one copy may run (a second start brings the first window forward),
/// sets up logging, and catches any unexpected error so it lands in log.txt.
/// </summary>
public partial class App : Application
{
    private static Mutex? _singleInstance;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    protected override void OnStartup(StartupEventArgs e)
    {
        // "--screenshot": a developer copy for website screenshots, next to the user's own app (see MainWindow.Screenshot)
        bool screenshot = e.Args.Contains("--screenshot");
        if (screenshot) Services.AppSettings.ReadOnly = true;
        _singleInstance = new Mutex(true, @"Local\FM27YouthRadar.SingleInstance", out bool isFirst);
        if (!isFirst && !screenshot)
        {
            // Already running: show that window instead of starting a second scanner.
            var me = Process.GetCurrentProcess();
            var other = Process.GetProcessesByName(me.ProcessName).FirstOrDefault(p => p.Id != me.Id && p.MainWindowHandle != 0);
            if (other != null)
            {
                ShowWindow(other.MainWindowHandle, 9 /* SW_RESTORE */);
                SetForegroundWindow(other.MainWindowHandle);
            }
            Shutdown();
            return;
        }

        Log.EchoToConsole = false;
        Log.Init();
        Log.Info("Desktop app started");
        // Colours first, before any window: last time's theme colours (the club logo isn't loaded yet).
        var settings = Services.AppSettings.Load();
        L.SetLanguage(settings.Language);   // before any window, so every text starts in the right language
        try
        {
            if (settings.ThemeAccent != null && settings.ThemeAccent2 != null)
                Services.ThemeManager.Apply((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(settings.ThemeAccent),
                                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(settings.ThemeAccent2));
            else
            {
                var (a, b) = Services.ThemeManager.Resolve(settings.Theme, null);
                Services.ThemeManager.Apply(a, b);
            }
        }
        catch (Exception ex) { Log.Warn($"Theme: {ex.Message}"); }

        DispatcherUnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task error", args.Exception);
            args.SetObserved();
        };
        base.OnStartup(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI error", e.Exception);
        MessageBox.Show(L.T("Der skete en uventet fejl. Detaljer er gemt i:") + "\n" + Log.FilePath,
            "WonderScout", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true; // keep the app running
    }
}
