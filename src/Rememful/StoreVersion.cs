using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace Rememful;

/// <summary>The copy from the Microsoft Store. The Store updates it, and Windows itself keeps the list of what starts with it.</summary>
public static class StoreVersion
{
    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    public static bool IsRunning { get; } = IsPackaged();

    private static bool IsPackaged()
    {
        int length = 0;
        return GetCurrentPackageFullName(ref length, null) != NoPackage;
    }

    /// <summary>
    /// Whether it starts with Windows. Setting it does nothing when the user has turned it off in the settings of Windows:
    /// only they can turn it on again, there.
    /// </summary>
    internal static bool StartsWithWindows
    {
        // Not on the window's thread, which must not wait for something that may need it.
        get => Task.Run(async () => (await StartupTask.GetAsync("Rememful")).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy).Result;
        set => Task.Run(async () =>
        {
            var task = await StartupTask.GetAsync("Rememful");
            if (value) await task.RequestEnableAsync();
            else task.Disable();
        }).Wait();
    }

    /// <summary>Whether Windows started it when the user signed in.</summary>
    internal static bool WasStartedByWindows
    {
        get
        {
            try { return IsRunning && AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
            catch (Exception e) { ErrorLog.Write("how it was started", e); return false; }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? name);
}
