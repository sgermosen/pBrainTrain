using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;

namespace BrainTrain.Tests;

/// <summary>Small limits for each address, and wide ones for each player.</summary>
public sealed class TightAddressLimitsApiFactory : ApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["RateLimiting:AddressPerMinute"] = "20",
        ["RateLimiting:AuthPerMinute"] = "6",
        ["RateLimiting:PurchasesPerMinute"] = "3",
        ["RateLimiting:NewAccountsPerDay"] = "3"
    };
}

/// <summary>
/// Guest accounts are free, so what an address can do in total has a ceiling of its own. Each test uses other
/// addresses, which arrive as from the reverse proxy: in X-Forwarded-For.
/// </summary>
public class AddressLimitsTests : IClassFixture<TightAddressLimitsApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    private readonly TightAddressLimitsApiFactory _factory;

    public AddressLimitsTests(TightAddressLimitsApiFactory factory) => _factory = factory;

    private HttpClient ClientAt(string address)
    {
        var client = _factory.CreateClient();
        MoveTo(client, address);
        return client;
    }

    private static void MoveTo(HttpClient client, string address)
    {
        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
    }

    private async Task<HttpClient> PlayerAtAsync(string address)
    {
        var client = ClientAt(address);
        await client.NewGuestAsync();
        return client;
    }

    private static Task<HttpResponseMessage> NewGuestAsync(HttpClient client, string? name = null, string? device = null) =>
        client.PostJson("/api/v1/auth/guest", new GuestRequest(device ?? $"device-{Guid.NewGuid():N}", name));

    private static async Task AssertLimitedAsync(HttpResponseMessage response, string code = "rate_limited") => Assert.Equal(
        (HttpStatusCode.TooManyRequests, code), (response.StatusCode, (await response.ReadProblemAsync()).Title));

    [Fact]
    public async Task AnAddressHasACeiling_HoweverManyPlayersItHas()
    {
        const string home = "203.0.113.1";
        HttpClient[] players = [await PlayerAtAsync(home), await PlayerAtAsync(home)];

        for (var i = 2; i < 20; i++)
            Assert.Equal(HttpStatusCode.OK, (await players[i % 2].GetAsync("/api/v1/me")).StatusCode);

        foreach (var player in players)
            await AssertLimitedAsync(await player.GetAsync("/api/v1/me"));
        MoveTo(players[0], "203.0.113.2");
        Assert.Equal(HttpStatusCode.OK, (await players[0].GetAsync("/api/v1/me")).StatusCode);
    }

    /// <summary>A customer of an IPv6 network gets a /64 and can change address at will within it.</summary>
    [Fact]
    public async Task AWholeIPv6Network_CountsAsOneAddress()
    {
        Task<HttpResponseMessage> LogInAsync(string address) =>
            ClientAt(address).PostJson("/api/v1/auth/login", new LoginRequest($"{Guid.NewGuid():N}@test.com", "no-es-la-clave"));

        for (var i = 1; i <= 6; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync($"2001:db8:1:1::{i}")).StatusCode);

        await AssertLimitedAsync(await LogInAsync("2001:db8:1:1:ffff:ffff:ffff:ffff"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("2001:db8:1:2::1")).StatusCode);
    }

    [Fact]
    public async Task NewAccounts_HaveADailyCapPerAddress()
    {
        var home = ClientAt("203.0.113.3");
        Assert.Equal(HttpStatusCode.BadRequest, (await NewGuestAsync(home, name: "x")).StatusCode); // creates nothing, so it does not count
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await NewGuestAsync(home)).StatusCode);

        await AssertLimitedAsync(await NewGuestAsync(home), "too_many_accounts");

        MoveTo(home, "203.0.113.4");
        Assert.Equal(HttpStatusCode.OK, (await NewGuestAsync(home)).StatusCode);
    }

    [Fact]
    public async Task AnAddressWithoutAccountsLeft_StillLetsItsPlayersIn_AndRegisteringIsNotAWayAround()
    {
        var home = ClientAt("203.0.113.5");
        var device = $"device-{Guid.NewGuid():N}";
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await NewGuestAsync(home, device: i == 0 ? device : null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await NewGuestAsync(home, device: device)).StatusCode);
        await AssertLimitedAsync(
            await home.PostJson("/api/v1/auth/register", new RegisterRequest($"{Guid.NewGuid():N}@test.com", "clave-segura-123", "Ana")),
            "too_many_accounts");
    }

    [Fact]
    public async Task PurchasesAndOrders_HaveAStricterLimit_WhichTheAddressShares()
    {
        const string home = "203.0.113.6";
        var buyer = await PlayerAtAsync(home);
        Task<HttpResponseMessage> OrderAsync(HttpClient client) =>
            client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(Coins300));
        await (await buyer.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
        await (await buyer.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
        await (await OrderAsync(buyer)).ReadAs<PayPalCreateOrderResponse>();

        var limited = await buyer.BuyAsync(Coins300);
        Assert.NotNull(limited.Headers.RetryAfter);
        await AssertLimitedAsync(limited);
        await AssertLimitedAsync(await buyer.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest("ORDER-1")));
        await AssertLimitedAsync(await OrderAsync(await PlayerAtAsync(home)));

        Assert.Equal(600, (await buyer.MeAsync()).Coins); // everything else goes on
        MoveTo(buyer, "203.0.113.7");
        await (await buyer.BuyAsync(Coins300)).ReadAs<PurchaseResponse>();
    }
}
