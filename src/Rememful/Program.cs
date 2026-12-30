using Velopack;

namespace Rememful;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception error) ErrorLog.Write("in the background", error); };
        try { Run(); }
        catch (Exception e)
        {
            // Without this it would just not be there, and nobody would know why.
            ErrorLog.Write("stopped", e);
            System.Windows.MessageBox.Show($"Rememful has to stop because of an error:\n\n{e.GetType().Name}: {e.Message}\n\nThe details are in\n{ErrorLog.File}",
                "Rememful", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            Environment.Exit(1);
        }
    }

    /// <summary>The updater has just started this new version, while nobody was using the PC.</summary>
    public static bool IsAfterUpdate { get; private set; }

    private static void Run()
    {
        // Must come first: the installer starts the program with special arguments during install,
        // update and uninstall, and this call handles them and exits.
        // The Microsoft Store does all that itself.
        if (!StoreVersion.IsRunning)
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => Autostart.Enabled = false)
                .OnRestarted(_ => IsAfterUpdate = true)
                .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
