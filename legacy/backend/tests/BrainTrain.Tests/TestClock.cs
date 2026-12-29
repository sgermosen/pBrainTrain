namespace BrainTrain.Tests;

/// <summary>
/// The clock of the game in the tests: real time until a test stops it at a moment, and from then on it only
/// moves when the test says so. Sessions, email codes and store tokens stay on real time.
/// </summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset? _stoppedAt;

    public override DateTimeOffset GetUtcNow() => _stoppedAt ?? DateTimeOffset.UtcNow;

    public void StopAt(DateTimeOffset moment) => _stoppedAt = moment;

    public void Advance(TimeSpan time) => _stoppedAt = GetUtcNow() + time;
}
