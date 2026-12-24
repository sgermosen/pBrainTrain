using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Domain;

namespace BrainTrain.Tests;

/// <summary>
/// After 8 p.m. in Santo Domingo it is already tomorrow in UTC, and the day of the game goes on. Each test stops the
/// clock in the evening, so that a day taken from UTC fails whatever the time at which the tests run.
/// </summary>
public class EveningTests
{
    private static void GoTo(ApiFactory factory, int day, int hour, int minute = 0) =>
        factory.Clock.StopAt(new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-4)));

    private static async Task<(HttpClient Client, long UserId)> GuestAsync(ApiFactory factory)
    {
        var client = factory.CreateClient();
        return (client, (await client.NewGuestAsync()).Profile.Id);
    }

    [Fact]
    public async Task TheCapsOfAdsAndFocus_AreStillFull()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 7, 19);
        var (client, userId) = await GuestAsync(factory);
        async Task<HttpStatusCode> AdAsync()
        {
            await factory.EditUserAsync(userId, s => s.SetProperty(u => u.Lives, 1)
                .SetProperty(u => u.LivesUpdatedAtUtc, factory.Clock.GetUtcNow().UtcDateTime));
            return (await client.PostJson("/api/v1/ads/reward-life", new { })).StatusCode;
        }
        async Task<int> FocusAsync() => (await (await client.FocusAsync()).ReadAs<FocusResultDto>()).XpEarned;
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.OK, await AdAsync());
        for (var i = 0; i < 3; i++) Assert.Equal(10, await FocusAsync());

        GoTo(factory, 7, 20, 30);
        Assert.Equal((HttpStatusCode.TooManyRequests, 0), (await AdAsync(), await FocusAsync()));
    }

    [Fact]
    public async Task TheDailyOfTheAfternoon_IsDone()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 7, 12);
        var (client, _) = await GuestAsync(factory);
        await client.PlayAsync(factory, mode: GameMode.Daily);

        GoTo(factory, 7, 20, 30);
        var status = await (await client.GetAsync("/api/v1/daily")).ReadAs<DailyStatusDto>();
        Assert.Equal((new DateOnly(2026, 12, 7), true), (status.Date, status.Completed));
        Assert.Equal(HttpStatusCode.Conflict, (await client.StartGameAsync(GameMode.Daily)).StatusCode);
    }

    [Fact]
    public async Task TheDailyLeftOpenInTheAfternoon_IsTheSameGame()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 7, 12);
        var (client, _) = await GuestAsync(factory);
        var open = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();

        GoTo(factory, 7, 20, 30);
        var again = await (await client.StartGameAsync(GameMode.Daily)).ReadAs<StartGameResponse>();
        Assert.Equal(open.SessionId, again.SessionId);
    }

    [Fact]
    public async Task AQuestOfTheAfternoon_IsPaid()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 7, 19);
        var (client, _) = await GuestAsync(factory);
        var quest = (await client.CompleteQuestsAsync(factory))[0];

        GoTo(factory, 7, 20, 30);
        Assert.Equal(HttpStatusCode.OK, (await client.ClaimAsync(quest)).StatusCode);
    }

    [Fact]
    public async Task OnSunday_TheWeekGoesOn()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 13, 12);
        var client = factory.CreateClient();
        var (email, password) = ("evening@example.com", "Evening-2026!");
        var auth = await (await client.PostJson("/api/v1/auth/register", new RegisterRequest(email, password, "Evening"))).ReadAs<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        await client.PlayAsync(factory);
        var earned = (await client.MeAsync()).WeeklyXp;
        Assert.True(earned > 0);

        GoTo(factory, 13, 20, 30);
        var login = await (await factory.CreateClient().PostJson("/api/v1/auth/login", new LoginRequest(email, password))).ReadAs<AuthResponse>();
        var rename = await (await client.PatchAsJsonAsync("/api/v1/me", new UpdateProfileRequest("Evening Two", null))).ReadAs<ProfileDto>();
        var purchase = await (await client.BuyAsync("braintrain.coins.pack300")).ReadAs<PurchaseResponse>();
        var table = await (await client.GetAsync("/api/v1/leaderboard/weekly")).ReadAs<LeaderboardDto>();
        Assert.Equal([earned, earned, earned, earned],
            [login.Profile.WeeklyXp, rename.WeeklyXp, purchase.Profile.WeeklyXp, table.MyWeeklyXp]);
    }

    [Fact]
    public async Task TheAdminPanel_CountsTheGamesOfTheAfternoon()
    {
        using var factory = new ApiFactory();
        GoTo(factory, 20, 12);
        var (client, _) = await GuestAsync(factory);
        await client.PlayAsync(factory);

        GoTo(factory, 20, 20, 30);
        var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        var stats = await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>();
        Assert.Equal((1, 1), (stats.DauToday, stats.SessionsToday));
    }
}
