using System.Net;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Tests;

public class GameClockTests
{
    private static GameClock ClockAt(string utc) => new(
        new ManualClock { Now = DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture) },
        Options.Create(new GameOptions()));

    [Theory]
    [InlineData("2026-12-08T00:00:00Z", 7)] // 8 p.m. of Monday the 7th in Santo Domingo
    [InlineData("2026-12-08T03:59:59Z", 7)]
    [InlineData("2026-12-08T04:00:00Z", 8)]
    [InlineData("2026-12-08T23:59:59Z", 8)]
    public void TheDayChanges_AtMidnightInSantoDomingo(string utc, int day) =>
        Assert.Equal(new DateOnly(2026, 12, day), ClockAt(utc).Today);

    [Fact]
    public void DayStart_IsTheFirstInstantOfTheDay()
    {
        var clock = ClockAt("2026-12-08T12:00:00Z");
        var day = new DateOnly(2026, 12, 14);

        var start = clock.DayStartUtc(day);

        Assert.Equal(new DateTime(2026, 12, 14, 4, 0, 0), start);
        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal((day, day.AddDays(-1)), (clock.DayOf(start), clock.DayOf(start.AddTicks(-1))));
    }
}

/// <summary>
/// A stored date can be ahead of today: rows written in the evening when days were UTC, or a change of
/// Game:DayOffsetHours. The day that was already counted must not be counted, or closed, again.
/// </summary>
public class FutureDateRulesTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    [Fact]
    public void Streak_WaitsForTheStoredDay_InsteadOfStartingAgain()
    {
        var user = new User { StreakDays = 9, BestStreakDays = 9, LastActivityDateUtc = Monday.AddDays(1) };

        Assert.False(ProgressionLogic.UpdateStreak(user, Monday));
        Assert.Equal((9, Monday.AddDays(1)), (user.StreakDays, user.LastActivityDateUtc));
        Assert.False(ProgressionLogic.UpdateStreak(user, Monday.AddDays(1)));
        Assert.True(ProgressionLogic.UpdateStreak(user, Monday.AddDays(2)));
        Assert.Equal(10, user.StreakDays);
    }

    [Fact]
    public void AWeekThatHasNotStartedYet_IsNotClosed()
    {
        var user = new User { LeagueTier = 3, WeeklyXp = 20, WeekStartUtc = Monday };
        var sunday = Monday.AddDays(-1);

        Assert.Equal((3, 20), ProgressionLogic.EffectiveLeague(user, sunday));
        ProgressionLogic.EnsureCurrentWeek(user, sunday);
        Assert.Equal((3, 20, Monday), (user.LeagueTier, user.WeeklyXp, user.WeekStartUtc));

        ProgressionLogic.EnsureCurrentWeek(user, Monday.AddDays(7));
        Assert.Equal((2, 0), (user.LeagueTier, user.WeeklyXp)); // closed once, when it ends
    }

    [Fact]
    public void QuestsOfTomorrow_AreNotHandedOutTwice()
    {
        var user = new User { QuestDateUtc = Monday.AddDays(1), SessionsToday = 3, QuestClaimedMask = 7 };

        ProgressionLogic.EnsureQuestDay(user, Monday);

        Assert.Equal((3, 7, Monday.AddDays(1)), (user.SessionsToday, user.QuestClaimedMask, user.QuestDateUtc));
    }
}

/// <summary>
/// A day of the game goes from midnight to midnight in Santo Domingo. In UTC it changed at 8 p.m.: whoever
/// played at 7 one evening and at 9 the next lost the streak.
/// </summary>
public class DayBoundaryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DayBoundaryTests(ApiFactory factory) => _factory = factory;

    /// <summary>Stops the clock at an hour of Santo Domingo in December 2026, whose 7th is a Monday.</summary>
    private void GoTo(int day, int hour, int minute = 0) =>
        _factory.Clock.StopAt(new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-4)));

    private async Task<(HttpClient Client, long UserId)> GuestAsync()
    {
        var client = _factory.CreateClient();
        return (client, (await client.NewGuestAsync()).Profile.Id);
    }

    [Fact]
    public async Task MondayAtSeven_AndTuesdayAtNine_AreAStreakOfTwo()
    {
        GoTo(7, 19);
        var (client, _) = await GuestAsync();
        Assert.Equal(1, (await client.PlayAsync(_factory)).Streak.Current);

        GoTo(8, 21);
        Assert.False((await client.MeAsync()).Streak.ActiveToday);
        Assert.Equal(new StreakDto(2, 2, true), (await client.PlayAsync(_factory)).Streak);
    }

    [Fact]
    public async Task OneEvening_IsOneDay()
    {
        GoTo(7, 19, 59);
        var (client, _) = await GuestAsync();
        await client.PlayAsync(_factory);

        GoTo(7, 20, 1);
        Assert.Equal(new StreakDto(1, 1, true), (await client.PlayAsync(_factory)).Streak);

        GoTo(8, 0, 1);
        Assert.Equal(new StreakDto(2, 2, true), (await client.PlayAsync(_factory)).Streak);
    }

    [Fact]
    public async Task ADailyThatCrossesMidnight_CountsForTheDayItWasServed()
    {
        GoTo(6, 12);
        var (client, userId) = await GuestAsync();
        await client.PlayAsync(_factory);

        GoTo(7, 23, 55);
        var game = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();
        GoTo(8, 0, 5);
        var result = await (await client.SubmitGameAsync(game.SessionId, new SubmitGameRequest([]))).ReadAs<GameResultDto>();

        Assert.Equal(new StreakDto(2, 2, false), result.Streak); // Sunday and Monday; Tuesday is still to be played
        var row = await _factory.UserRowAsync(userId);
        Assert.Equal((new DateOnly(2026, 12, 8), 1), (row.QuestDateUtc, row.SessionsToday)); // for the quests it is a game of Tuesday
        Assert.False((await (await client.GetAsync("/api/v1/daily")).ReadAs<DailyStatusDto>()).Completed);
        Assert.Equal(new StreakDto(3, 3, true), (await client.PlayAsync(_factory, mode: GameMode.Daily)).Streak);
        var days = await _factory.WithDbAsync(db => db.DailyChallengeEntries.AsNoTracking()
            .Where(d => d.UserId == userId).OrderBy(d => d.DateUtc).Select(d => d.DateUtc).ToListAsync());
        Assert.Equal([new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8)], days);
    }

    [Fact]
    public async Task TwoGamesOfOneDaily_FinishedAfterMidnight_CountOnce()
    {
        GoTo(7, 23, 50);
        var (client, userId) = await GuestAsync();
        var game = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();
        var twin = Guid.NewGuid(); // what two starts at the same instant leave
        await _factory.WithDbAsync(async db =>
        {
            var open = await db.GameSessions.AsNoTracking().SingleAsync(s => s.Id == game.SessionId);
            open.Id = twin;
            db.GameSessions.Add(open);
            return await db.SaveChangesAsync();
        });

        GoTo(8, 0, 5);
        await (await client.SubmitGameAsync(game.SessionId, new SubmitGameRequest([]))).ReadAs<GameResultDto>();
        var again = await client.SubmitGameAsync(twin, new SubmitGameRequest([]));

        Assert.Equal((HttpStatusCode.Conflict, "daily_done"), (again.StatusCode, (await again.ReadProblemAsync()).Title));
        Assert.Equal(1, (await _factory.UserRowAsync(userId)).DailyChallengesCompleted);
    }

    [Fact]
    public async Task TheLeagueWeek_EndsOnMondayAtMidnight()
    {
        GoTo(13, 20, 30); // Sunday
        var (client, _) = await GuestAsync();
        var earned = (await client.PlayAsync(_factory, correct: 3)).Profile.WeeklyXp;
        Assert.True(earned > 0);

        var league = await (await client.GetAsync("/api/v1/leagues/me")).ReadAs<LeagueStatusDto>();
        Assert.Equal((earned, new DateTime(2026, 12, 14, 4, 0, 0)), (league.WeeklyXp, league.WeekEndsUtc));

        GoTo(13, 23, 59);
        Assert.Equal(earned, (await client.MeAsync()).WeeklyXp);
        GoTo(14, 0, 0);
        Assert.Equal(0, (await client.MeAsync()).WeeklyXp);
    }

    [Fact]
    public async Task QuestsAndCaps_LastUntilMidnight()
    {
        GoTo(7, 19);
        var (client, _) = await GuestAsync();
        var quest = (await client.CompleteQuestsAsync(_factory))[0];
        await (await client.ClaimAsync(quest)).ReadAs<QuestClaimResponse>();
        for (var i = 0; i < 5; i++)
            await (await client.TrainAsync("math_sprint", 60)).ReadAs<MinigameResultDto>();

        GoTo(7, 21);
        Assert.True((await client.QuestsAsync())[0].Claimed);
        Assert.Equal(0, (await (await client.TrainAsync("math_sprint", 60)).ReadAs<MinigameResultDto>()).XpEarned);

        GoTo(8, 0, 1);
        Assert.All(await client.QuestsAsync(), q => Assert.Equal((0, false), (q.Progress, q.Claimed)));
        Assert.Equal(60, (await (await client.TrainAsync("math_sprint", 60)).ReadAs<MinigameResultDto>()).XpEarned);
    }

    [Fact]
    public async Task CapsStoredForTomorrow_AreNotRefilledToday()
    {
        GoTo(7, 21);
        var (client, userId) = await GuestAsync();
        await (await client.StartGameAsync()).ReadAs<StartGameResponse>(); // a life is missing
        var tomorrow = new DateOnly(2026, 12, 8);
        await _factory.EditUserAsync(userId, s => s
            .SetProperty(u => u.StreakDays, 9).SetProperty(u => u.LastActivityDateUtc, tomorrow)
            .SetProperty(u => u.AdRewardsToday, 5).SetProperty(u => u.AdRewardDateUtc, tomorrow)
            .SetProperty(u => u.MinigameXpToday, 300).SetProperty(u => u.MinigameDateUtc, tomorrow)
            .SetProperty(u => u.FocusXpToday, 30).SetProperty(u => u.FocusDateUtc, tomorrow));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostJson("/api/v1/ads/reward-life", new { })).StatusCode);
        var training = await (await client.TrainAsync("math_sprint", 60)).ReadAs<MinigameResultDto>();
        var focus = await (await client.FocusAsync()).ReadAs<FocusResultDto>();
        Assert.Equal((0, 0), (training.XpEarned, focus.XpEarned));
        Assert.Equal((9, true), (focus.Streak.Current, focus.Streak.ActiveToday));
        Assert.True((await client.MeAsync()).Streak.ActiveToday);
    }

    [Fact]
    public async Task AFocusSessionStoredForTomorrow_CompletesTheQuestOfToday()
    {
        GoTo(1, 21);
        var (client, userId) = await GuestAsync();
        var day = Enumerable.Range(1, 28).Select(d => new DateOnly(2026, 12, d))
            .First(d => QuestService.TodayQuests(userId, d).Any(q => q.Code == "q_focus1"));
        GoTo(day.Day, 21);
        await _factory.EditUserAsync(userId, s => s.SetProperty(u => u.FocusDateUtc, day.AddDays(1)));

        Assert.True((await client.QuestsAsync()).Single(q => q.Code == "q_focus1").Completed);
    }

    [Fact]
    public async Task TheAdminPanel_CountsTheSameDay()
    {
        GoTo(20, 19);
        await GuestAsync();
        GoTo(20, 21);
        var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        var evening = await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>();
        GoTo(21, 0, 1);
        var nextDay = await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>();

        Assert.Equal((1, 0), (evening.NewUsersToday, nextDay.NewUsersToday));
    }
}
