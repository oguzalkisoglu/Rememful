using System.Windows.Input;
using System.Windows.Threading;

namespace Rememful;

/// <summary>
/// Like Alt+Tab: the keys open the list, each further press while Alt is still held moves down, and letting go pastes.
/// Letting go without a further press does nothing, so a single press opens the list as usual.
/// </summary>
internal sealed class HoldToChoose(Func<ModifierKeys, bool> isAnyDown)
{
    private sealed class Hold
    {
        public volatile bool Ended;
        public int EndedAt;
        public bool Choosing;
    }

    private Hold? _hold;

    /// <summary>The user moved down at least once and has not let go.</summary>
    public bool IsChoosing => _hold?.Choosing == true;

    /// <summary>The user let go after moving down.</summary>
    public event Action? LetGo;

    /// <summary>The keys were pressed. Call it before the list opens: that takes a moment, and the user may let go meanwhile.</summary>
    public void Begin(ModifierKeys modifiers)
    {
        var hold = _hold = new Hold();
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
        return hold.Choosing = true;
    }

    /// <summary>The user did something else, so letting go must not paste.</summary>
    public void Cancel() => _hold = null;
}
