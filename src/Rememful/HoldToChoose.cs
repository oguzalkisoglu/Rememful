using System.Windows.Input;
using System.Windows.Threading;

namespace Rememful;

/// <summary>
/// Like Alt+Tab: the keys open the list, each further press while Alt is still held moves down, and letting go pastes.
/// Keeping both keys down runs down the list, faster and faster. Tab goes to the next category, S reads text on the screen, Esc closes the list.
/// Letting go without having moved does nothing, so a single press opens the list as usual.
/// </summary>
/// <param name="catchKeys">Starts to get keys before Windows does, see <see cref="KeyCatcher"/>.</param>
internal sealed class HoldToChoose(Func<ModifierKeys, bool> isAnyDown, Func<Key, bool> isDown, Func<Func<Key, bool>, IDisposable>? catchKeys = null)
{
    /// <summary>How long both keys are down before the list starts to run. Longer at first: opening it slowly is no wish to move.</summary>
    internal static readonly TimeSpan FirstWait = TimeSpan.FromMilliseconds(700), Wait = TimeSpan.FromMilliseconds(400);

    /// <summary>The time between two items while the list runs, for each item after the first.</summary>
    internal static TimeSpan StepTime(int step) => TimeSpan.FromMilliseconds(Math.Max(35, 200 * Math.Pow(0.88, step)));

    private sealed class Hold
    {
        public volatile bool Ended;
        public int EndedAt;
        public bool Choosing;
        public ModifierKeys Modifiers;
        public Key Key;
        public IDisposable? Catcher;
    }

    private volatile Hold? _hold;
    private DispatcherTimer? _run;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    /// <summary>The user moved at least once and has not let go.</summary>
    public bool IsChoosing => _hold?.Choosing == true;

    /// <summary>The user let go after moving.</summary>
    public event Action? LetGo;

    /// <summary>Both keys are still down, so it is time for the next item.</summary>
    public event Action? RunOn;

    /// <summary>Tab: 1 for the next category, or -1 with Shift.</summary>
    public event Action<int>? CategoryWanted;

    public event Action? CloseWanted;

    /// <summary>S: copy text from the screen.</summary>
    public event Action? ScreenWanted;

    /// <summary>The keys were pressed. Call it before the list opens: that takes a moment, and the user may let go meanwhile.</summary>
    public void Begin(ModifierKeys modifiers, Key key)
    {
        Cancel();
        var hold = _hold = new Hold { Modifiers = modifiers, Key = key };
        if (modifiers != ModifierKeys.None) hold.Catcher = catchKeys?.Invoke(pressed => Take(hold, pressed));
        RunAfter(FirstWait, hold);
        _ = Task.Run(async () =>
        {
            while (isAnyDown(modifiers))
            {
                if (_hold != hold) return;
                await Task.Delay(10);
            }
            hold.EndedAt = Environment.TickCount;
            hold.Ended = true;
            // With this priority, a press that is still waiting comes first.
            _ = _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (_hold != hold) return;
                Cancel();
                if (hold.Choosing) LetGo?.Invoke();
            });
        });
    }

    /// <summary>The keys were pressed again. Returns false if the user had let go before that.</summary>
    /// <param name="time">When, in the milliseconds of <see cref="Environment.TickCount"/>.</param>
    public bool PressAgain(int time)
    {
        if (_hold is not { } hold || (hold.Ended && unchecked(time - hold.EndedAt) > 0)) return false;
        RunAfter(Wait, hold);
        return hold.Choosing = true;
    }

    /// <summary>For the key catcher, on its thread.</summary>
    internal bool TakeKey(Key key) => _hold is { } hold && Take(hold, key);

    private bool Take(Hold hold, Key key)
    {
        if (_hold != hold || key is not (Key.Tab or Key.Escape or Key.S) || key == hold.Key || !isAnyDown(hold.Modifiers)) return false;
        // Shift cannot mean "back" if it is held all the time.
        int step = !hold.Modifiers.HasFlag(ModifierKeys.Shift) && isAnyDown(ModifierKeys.Shift) ? -1 : 1;
        _dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_hold != hold) return;
            if (key == Key.Escape) { CloseWanted?.Invoke(); return; }
            if (key == Key.S) { ScreenWanted?.Invoke(); return; }
            hold.Choosing = true;
            RunAfter(Wait, hold);
            CategoryWanted?.Invoke(step);
        });
        return true;
    }

    private void RunAfter(TimeSpan wait, Hold hold)
    {
        _run?.Stop();
        int step = 0;
        var timer = _run = new DispatcherTimer(DispatcherPriority.Input) { Interval = wait };
        timer.Tick += (_, _) =>
        {
            if (_hold != hold || hold.Ended || !isDown(hold.Key)) { timer.Stop(); return; }
            timer.Interval = StepTime(step++);
            hold.Choosing = true;
            RunOn?.Invoke();
        };
        timer.Start();
    }

    /// <summary>The user did something else, so letting go must not paste.</summary>
    public void Cancel()
    {
        _hold?.Catcher?.Dispose();
        _hold = null;
        _run?.Stop();
    }
}
