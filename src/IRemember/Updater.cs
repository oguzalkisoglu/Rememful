using Velopack;
using Velopack.Sources;

namespace IRemember;

/// <summary>Looks for new versions on GitHub, downloads them and installs them while nobody is using the PC.</summary>
public static class Updater
{
    public const string Repository = "https://github.com/oguzalkisoglu/IRemember";
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(2), Between = TimeSpan.FromHours(6), Idle = TimeSpan.FromMinutes(2);

    /// <summary>Runs until an update is about to be installed; then <paramref name="exit"/> must close the app, which starts again by itself.</summary>
    public static async Task RunAsync(Func<bool> isEnabled, Func<bool> isWindowOpen, Action exit)
    {
        var updates = new UpdateManager(new GithubSource(Repository, accessToken: null, prerelease: false));
        if (!updates.IsInstalled) return; // started from the source code
        for (var wait = FirstCheck; ; wait = Between)
        {
            await Task.Delay(wait);
            if (!isEnabled()) continue;
            try
            {
                if (await updates.CheckForUpdatesAsync() is not { } update) continue;
                await updates.DownloadUpdatesAsync(update); // also compares the checksum
                while (isEnabled() && !IsGoodMoment(isWindowOpen(), Native.IdleTime())) await Task.Delay(TimeSpan.FromSeconds(15));
                if (!isEnabled()) continue;
                updates.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: true);
            }
            catch (Exception) { continue; } // no internet, or GitHub is busy: the next check will do
            exit();
            return;
        }
    }

    /// <summary>The app is away for a few seconds and would miss what is copied then.</summary>
    public static bool IsGoodMoment(bool windowOpen, TimeSpan idle) => !windowOpen && idle >= Idle;
}
