using Velopack;

namespace Rememful;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must come first: the installer starts the program with special arguments during install,
        // update and uninstall, and this call handles them and exits.
        // The Microsoft Store does all that itself.
        if (!StoreVersion.IsRunning)
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => Autostart.Enabled = false)
                .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
