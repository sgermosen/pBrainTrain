using System.Net;
using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrainTrain.Tests;

/// <summary>
/// Every operation that writes a player's row, while another request changes that row between its read and
/// its save: all of them have to notice and run again. A new operation that writes players goes here too.
/// </summary>
public class PlayerWritesTests : IClassFixture<ApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    private readonly ApiFactory _factory;

    public PlayerWritesTests(ApiFactory factory) => _factory = factory;

    /// <summary>Name → what the player needs beforehand; it returns the request to interfere with.</summary>
    private static readonly Dictionary<string, Func<PlayerWritesTests, HttpClient, long, Task<Func<Task<HttpResponseMessage>>>>> Operations = new()
    {
        ["start a game"] = (_, client, _) => Ready(() => client.StartGameAsync()),
        ["submit a game"] = async (t, client, _) =>
        {
            var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
            var answers = await t._factory.AnswersAsync(game.Questions, 3);
            return () => client.SubmitGameAsync(game.SessionId, answers);
        },
        ["create a duel"] = (_, client, _) => Ready(() => client.PostJson("/api/v1/duels", new DuelCreateRequest(false))),
        ["join a duel"] = async (t, client, _) =>
        {
            var duel = await t.RivalDuelAsync();
            return () => client.PostJson("/api/v1/duels/join", new DuelJoinRequest(duel.Code));
        },
        ["random duel"] = (_, client, _) => Ready(() => client.PostJson("/api/v1/duels/random", new { })),
        ["list duels, which closes one that I won"] = async (t, client, _) =>
        {
            var duel = await t.RivalDuelAsync();
            await (await client.PostJson("/api/v1/duels/join", new DuelJoinRequest(duel.Code))).ReadAs<DuelStartResponse>();
            await t._factory.WithDbAsync(db => db.Duels.Where(d => d.Id == duel.Id).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.ChallengerScore, 1)
                .SetProperty(d => d.OpponentScore, 6)));
            return () => client.GetAsync("/api/v1/duels/mine");
        },
        ["training game"] = (_, client, _) => Ready(() => client.TrainAsync("math_sprint", 10)),
        ["focus session"] = (_, client, _) => Ready(client.FocusAsync),
        ["claim a quest"] = async (t, client, _) =>
        {
            var quest = (await client.CompleteQuestsAsync(t._factory))[0];
            return () => client.ClaimAsync(quest);
        },
        ["store purchase"] = (_, client, _) => Ready(() => client.BuyAsync(Coins300)),
        ["PayPal capture"] = async (_, client, _) =>
        {
            var order = await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(Coins300)))
                .ReadAs<PayPalCreateOrderResponse>();
            return () => client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(order.OrderId));
        },
        ["refund"] = async (t, client, _) =>
        {
            var transaction = PlayerActions.NewTransactionId();
            await (await client.BuyAsync(Coins300, transaction)).ReadAs<PurchaseResponse>();
            return async () =>
            {
                using var scope = t._factory.Services.CreateScope();
                var outcome = await scope.ServiceProvider.GetRequiredService<StoreService>()
                    .RevokeAsync(StorePlatform.Test, transaction, productId: null, recordIfUnknown: false, default);
                return new HttpResponseMessage(outcome == RevokeOutcome.Revoked ? HttpStatusCode.OK : HttpStatusCode.Conflict);
            };
        },
        ["refill with coins"] = async (_, client, _) =>
        {
            await (await client.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
            await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
            return () => client.PostJson("/api/v1/store/refill-with-coins", new { });
        },
        ["buy an avatar"] = async (_, client, _) =>
        {
            await (await client.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
            return () => client.PostJson("/api/v1/avatars/buy", new AvatarBuyRequest("monkey"));
        },
        ["life for an ad"] = async (_, client, _) =>
        {
            await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
            return () => client.PostJson("/api/v1/ads/reward-life", new { });
        },
        ["review pack"] = async (t, client, _) =>
        {
            await client.PlayAsync(t._factory);
            return () => client.GetAsync("/api/v1/practice/pack");
        },
        ["edit the profile"] = (_, client, _) => Ready(() => client.PatchAsync("/api/v1/me",
            JsonContent.Create(new UpdateProfileRequest("Nombre Nuevo", null), options: TestClientExtensions.Json))),
        ["name reset by the admin"] = (t, _, userId) =>
        {
            var admin = t._factory.CreateClient();
            admin.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
            return Ready(() => admin.PostJson($"/api/admin/users/{userId}/reset-name", new { }));
        },
        ["guest who registers"] = (_, client, _) => Ready(() =>
            client.PostJson("/api/v1/auth/upgrade", new UpgradeRequest($"{Guid.NewGuid():N}@example.com", "una-clave-larga"))),
        ["password reset"] = async (t, client, _) =>
        {
            var email = $"{Guid.NewGuid():N}@example.com";
            await (await client.PostJson("/api/v1/auth/upgrade", new UpgradeRequest(email, "una-clave-larga"))).ReadAs<AuthResponse>();
            await client.PostJson("/api/v1/auth/forgot-password", new ForgotPasswordRequest(email));
            var code = FakeEmailSender.CodeIn(await t._factory.Emails.WaitForAsync(email));
            return () => client.PostJson("/api/v1/auth/reset-password", new ResetPasswordRequest(email, code, "otra-clave-larga"));
        }
    };

    public static TheoryData<string> OperationNames => new(Operations.Keys);

    private static Task<Func<Task<HttpResponseMessage>>> Ready(Func<Task<HttpResponseMessage>> request) => Task.FromResult(request);

    private async Task<DuelDto> RivalDuelAsync()
    {
        var rival = _factory.CreateClient();
        await rival.NewGuestAsync();
        return (await (await rival.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>()).Duel;
    }

    [Theory]
    [MemberData(nameof(OperationNames))]
    public async Task AChangeBetweenItsReadAndItsSave_MakesItRunAgain(string operation)
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        var request = await Operations[operation](this, client, userId);

        var interfered = false;
        _factory.Probe.OnSaving = async db =>
        {
            var changed = db.ChangeTracker.Entries<User>()
                .Where(e => e.State == EntityState.Modified).Select(e => e.Entity.Id).ToArray();
            if (interfered || changed.Length == 0)
                return;
            interfered = true;
            await db.Users.Where(u => changed.Contains(u.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Version, u => u.Version + 1));
        };
        HttpResponseMessage response;
        try
        {
            response = await request();
        }
        finally
        {
            _factory.Probe.OnSaving = null;
        }

        Assert.True(interfered, "It did not save the player's row.");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Deleting the account saves no tracked row, so the table above cannot interfere with it. What can happen
    /// to it is a deadlock with something that this player is saving at the same time.
    /// </summary>
    [Fact]
    public async Task ADeadlockWhileDeletingTheAccount_MakesItRunAgain()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        await client.PlayAsync(_factory);

        var deletions = 0;
        _factory.Probe.OnBulkWriting = sql =>
            sql.Contains("DELETE FROM \"Users\"", StringComparison.Ordinal) && ++deletions == 1
                ? throw new PostgresException("deadlock detected", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected)
                : Task.CompletedTask;
        HttpResponseMessage response;
        try
        {
            response = await client.PostJson("/api/v1/me/delete", new { });
        }
        finally
        {
            _factory.Probe.OnBulkWriting = null;
        }

        Assert.Equal((HttpStatusCode.NoContent, 2), (response.StatusCode, deletions));
        Assert.Equal((false, false), await _factory.WithDbAsync(async db => (
            await db.Users.AnyAsync(u => u.Id == userId), await db.GameSessions.AnyAsync(s => s.UserId == userId))));
    }

    /// <summary>ExecuteUpdate knows nothing about the version: whoever writes a player's row with it has to add the 1.</summary>
    [Fact]
    public async Task ReleasingADeviceForANewGuest_AlsoRaisesTheVersion()
    {
        var auth = await _factory.CreateClient().NewGuestAsync();
        var device = (await _factory.UserRowAsync(auth.Profile.Id)).DeviceId!;
        await _factory.EditUserAsync(auth.Profile.Id, s => s.SetProperty(u => u.IsGuest, false));

        await (await _factory.CreateClient().PostJson("/api/v1/auth/guest", new GuestRequest(device, "Otra")))
            .ReadAs<AuthResponse>();

        var released = await _factory.UserRowAsync(auth.Profile.Id);
        Assert.Equal((null, 1), (released.DeviceId, released.Version));
    }
}
