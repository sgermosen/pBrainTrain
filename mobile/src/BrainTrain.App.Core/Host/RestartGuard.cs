namespace BrainTrain.App.Core.Host;

/// <summary>
/// Android kills the process that draws the page when it needs the memory, and building the page again is enough. But a
/// page that dies over and over would never stop: after a few in a row it is the player who asks to try again.
/// </summary>
public sealed class RestartGuard(TimeProvider clock)
{
    public const int Most = 3;
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(1);

    private readonly Queue<DateTimeOffset> _restarts = new();

    /// <summary>Call it once for each death. true if the page may be built again right away.</summary>
    public bool MayRestart()
    {
        var now = clock.GetUtcNow();
        while (_restarts.TryPeek(out var first) && now - first > Within)
            _restarts.Dequeue();
        if (_restarts.Count >= Most)
            return false;
        _restarts.Enqueue(now);
        return true;
    }

    /// <summary>The player asked for another try.</summary>
    public void Reset() => _restarts.Clear();
}
