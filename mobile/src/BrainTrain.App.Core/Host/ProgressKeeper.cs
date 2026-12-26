namespace BrainTrain.App.Core.Host;

/// <summary>
/// Keeps the progress of the player: off the thread that asks, in order, and never an older copy over a newer one.
/// The page counts its saves, so a page that began without its progress (the answer to its hello came late, somebody
/// wiped the storage of the web view) shows up with a lower count and cannot erase what is stored.
/// </summary>
public sealed class ProgressKeeper
{
    private readonly ProgressFiles _files;
    private readonly Action<Exception>? _onError;
    private readonly Lock _lock = new();
    private List<string> _waiting = [];
    private Task _work;

    // Only the work queue touches these.
    private string? _newest;
    private long _saves = -1;
    private bool _unwritten;
    private bool _turnedDown;

    /// <param name="onError">A write that failed (a full disk). It is tried again with the next save or flush.</param>
    public ProgressKeeper(ProgressFiles files, Action<Exception>? onError = null)
    {
        _files = files;
        _onError = onError;
        _work = Task.Run(() =>
        {
            _newest = _files.Read();
            _saves = _newest is null ? -1 : ProgressFiles.SavesIn(_newest) ?? -1;
        });
    }

    /// <summary>The newest copy there is, counting everything saved until now. null for a new player.</summary>
    public Task<string?> LoadAsync()
    {
        lock (_lock)
        {
            var read = _work.ContinueWith(_ => _newest, TaskScheduler.Default);
            _work = read;
            return read;
        }
    }

    /// <summary>Returns at once: the copy is checked and written behind, after those that came before it.</summary>
    public void Save(string progress)
    {
        lock (_lock)
        {
            _waiting.Add(progress);
            Queue();
        }
    }

    /// <summary>Waits until everything saved until now is on disk.</summary>
    /// <returns>false if it took longer than <paramref name="patience"/>; the work goes on.</returns>
    public bool Flush(TimeSpan patience)
    {
        Task work;
        lock (_lock)
        {
            Queue();
            work = _work;
        }
        return Task.WaitAny([work], patience) == 0;
    }

    /// <summary>
    /// Whether the last copy handed over is safe on disk. A write that failed is tried once more before answering. A copy
    /// that was turned down never is.
    /// </summary>
    public Task<bool> IsKeptAsync()
    {
        lock (_lock)
        {
            Queue();
            var kept = _work.ContinueWith(_ => !_unwritten && !_turnedDown, TaskScheduler.Default);
            _work = kept;
            return kept;
        }
    }

    private void Queue() => _work = _work.ContinueWith(_ => Write(), TaskScheduler.Default);

    private void Write()
    {
        List<string> waiting;
        lock (_lock)
            (waiting, _waiting) = (_waiting, []);

        // Several may have come while the last one was being written: only the newest needs the disk.
        foreach (var progress in waiting)
        {
            var saves = ProgressFiles.SavesIn(progress);
            _turnedDown = saves is null || saves < _saves;
            if (!_turnedDown)
                (_newest, _saves, _unwritten) = (progress, saves!.Value, true);
        }
        if (!_unwritten)
            return;
        try
        {
            _files.Write(_newest!);
            _unwritten = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _onError?.Invoke(e);
        }
    }
}
