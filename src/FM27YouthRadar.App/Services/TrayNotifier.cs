using FM27YouthRadar.Core.Logging;

namespace FM27YouthRadar.App.Services;

/// <summary>
/// A small radar icon in the Windows tray that shows Windows notifications ("Ny wonderkid fundet")
/// when Youth Radar is not the active window. Clicking the notification or the icon brings the app forward.
/// Uses Windows' built-in NotifyIcon, no extra packages.
/// </summary>
public sealed class TrayNotifier : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon;
    private object? _lastTag;

    /// <summary>Raised when the user clicks a notification; carries the tag given to Show (e.g. a player).</summary>
    public event Action<object?>? NotificationClicked;

    /// <summary>Raised when the tray icon itself is clicked.</summary>
    public event Action? IconClicked;

    public TrayNotifier()
    {
        _icon = new System.Windows.Forms.NotifyIcon { Text = "FM27 Youth Radar", Visible = true };
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (res != null) _icon.Icon = new System.Drawing.Icon(res.Stream);
        }
        catch (Exception ex) { Log.Warn($"Tray icon could not load app.ico: {ex.Message}"); }
        _icon.Icon ??= System.Drawing.SystemIcons.Information;

        _icon.BalloonTipClicked += (_, _) => NotificationClicked?.Invoke(_lastTag);
        _icon.MouseClick += (_, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) IconClicked?.Invoke(); };
    }

    public void Show(string title, string text, object? tag = null)
    {
        _lastTag = tag;
        try { _icon.ShowBalloonTip(8000, title, text, System.Windows.Forms.ToolTipIcon.None); }
        catch (Exception ex) { Log.Warn($"Windows notification failed: {ex.Message}"); }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
