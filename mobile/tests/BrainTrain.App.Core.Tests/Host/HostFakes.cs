using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

/// <summary>A phone that writes down what it is asked, and a UI thread that only runs when the test says so.</summary>
internal sealed class Phone : IGameShell
{
    public Edges Edges { get; set; } = new(30, 24);
    public bool HasPolicy { get; set; }
    public bool CanContribute { get; set; }
    public bool HasSource { get; set; }
    public List<string> Told { get; } = [];
    public List<string> Done { get; } = [];
    public Queue<Action> Ui { get; } = new();
    private int _uiThread;

    public void Post(string message) => Told.Add(message);
    public void Shown() => Done.Add("shown");
    public void Vibrate(Buzz kind) => Done.Add($"vibrate {kind}");
    public void Share(string text) => Done.Add($"share {text}");
    public void OpenPolicy() => Done.Add("policy");
    public void OpenContribute() => Done.Add("contribute");
    public void OpenSource() => Done.Add("source");
    public TaskCompletionSource<CopyEnd> Kept { get; } = new();
    public TaskCompletionSource<string?> Picked { get; } = new();
    public Task<CopyEnd> KeepCopyAsync(string progress) { Done.Add($"keep {progress}"); return Kept.Task; }
    public Task<string?> PickCopyAsync() { Done.Add("pick"); return Picked.Task; }
    public void Leave() => Done.Add("leave");

    public void OnUi(Action action) { lock (Ui) Ui.Enqueue(action); }

    /// <summary>As MainThread.BeginInvokeOnMainThread does: who is already there does not wait for a turn.</summary>
    public void OnMainThread(Action action)
    {
        if (Environment.CurrentManagedThreadId == _uiThread) action();
        else OnUi(action);
    }

    public void RunUi()
    {
        _uiThread = Environment.CurrentManagedThreadId;
        while (true)
        {
            Action? action;
            lock (Ui)
                if (!Ui.TryDequeue(out action)) return;
            action();
        }
    }
}

/// <summary>The preferences of a phone that nobody switches off.</summary>
internal sealed class InMemoryPreferences : IAppPreferences
{
    private readonly Dictionary<string, string> _values = [];

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string? value)
    {
        if (value is null) _values.Remove(key);
        else _values[key] = value;
    }
}

/// <summary>A clock that only moves when the test says so, and with it whatever waits for a time.</summary>
internal sealed class TestClock : TimeProvider
{
    private readonly List<Alarm> _alarms = [];
    private DateTimeOffset _now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var alarm = new Alarm(this, () => callback(state));
        alarm.Change(dueTime, period);
        lock (_alarms) _alarms.Add(alarm);
        return alarm;
    }

    public void Advance(TimeSpan time)
    {
        _now += time;
        List<Alarm> due;
        lock (_alarms) due = [.. _alarms.Where(alarm => alarm.At <= _now)];
        foreach (var alarm in due) alarm.Ring();
    }

    private sealed class Alarm(TestClock clock, Action ring) : ITimer
    {
        public DateTimeOffset? At { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            At = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime;
            return true;
        }

        public void Ring() { At = null; ring(); }
        public void Dispose() => At = null;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
