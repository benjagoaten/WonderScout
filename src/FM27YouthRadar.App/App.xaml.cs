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
        _singleInstance = new Mutex(true, @"Local\FM27YouthRadar.SingleInstance", out bool isFirst);
        if (!isFirst)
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
        MessageBox.Show($"Der skete en uventet fejl. Detaljer er gemt i:\n{Log.FilePath}",
            "FM27 Youth Radar", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true; // keep the app running
    }
}
