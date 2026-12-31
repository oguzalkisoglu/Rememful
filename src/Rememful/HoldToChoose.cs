using System.Windows.Input;
using System.Windows.Threading;

namespace Rememful;

/// <summary>
/// Like Alt+Tab: the keys open the list, each further press while Alt is still held moves down, and letting go pastes.
/// Keeping both keys down runs down the list, faster and faster.
/// Letting go without having moved does nothing, so a single press opens the list as usual.
/// </summary>
internal sealed class HoldToChoose(Func<ModifierKeys, bool> isAnyDown, Func<Key, bool> isDown)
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
        public Key Key;
    }

    private Hold? _hold;
    private DispatcherTimer? _run;

    /// <summary>The user moved down at least once and has not let go.</summary>
    public bool IsChoosing => _hold?.Choosing == true;

    /// <summary>The user let go after moving down.</summary>
    public event Action? LetGo;

    /// <summary>Both keys are still down, so it is time for the next item.</summary>
    public event Action? RunOn;

    /// <summary>The keys were pressed. Call it before the list opens: that takes a moment, and the user may let go meanwhile.</summary>
    public void Begin(ModifierKeys modifiers, Key key)
    {
        var hold = _hold = new Hold { Key = key };
        RunAfter(FirstWait, hold);
        var dispatcher = Dispatcher.CurrentDispatcher;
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
            _ = dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (_hold != hold) return;
                _hold = null;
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
        _hold = null;
        _run?.Stop();
    }
}
