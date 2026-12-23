using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// The time and the day of the game. The day does not change at midnight UTC, which is 8 p.m. in Santo
/// Domingo and splits an evening of play in two, but at midnight of Game:DayOffsetHours, the same for
/// everybody so that the daily challenge and the weekly leagues are the same for everybody too. Streaks,
/// quests, daily caps, the daily challenge and the league week all ask here what day it is.
/// </summary>
public sealed class GameClock(TimeProvider time, IOptions<GameOptions> options)
{
    private readonly TimeSpan _offset = TimeSpan.FromHours(options.Value.DayOffsetHours);

    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public DateOnly Today => DayOf(UtcNow);

    /// <summary>The game day of an instant.</summary>
    public DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(utc + _offset);

    /// <summary>The instant (UTC) at which a game day starts.</summary>
    public DateTime DayStartUtc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) - _offset;

    /// <summary>The instant (UTC) at which the league week of a day closes: the start of the next Monday.</summary>
    public DateTime WeekEndsUtc(DateOnly day) => DayStartUtc(ProgressionLogic.WeekStart(day).AddDays(7));
}
