using Velopack;

namespace FM27YouthRadar.App;

/// <summary>
/// The real start of the program. Velopack (installer + auto-updates) must run before anything else:
/// during install, update and uninstall it starts the exe with special arguments, does its work and exits.
/// After that the normal WPF app starts.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
