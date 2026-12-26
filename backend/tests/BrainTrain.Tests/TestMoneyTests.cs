using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>The API as on the real server, with the three stores behind it. PayPal is in its sandbox.</summary>
public class ProductionApiFactory : StoreApiFactory
{
    private const long FirstTestPlayer = 900_001;
    private long _testPlayersLeft;

    public ProductionApiFactory() => _testPlayersLeft = TestPlayers;

    protected virtual int TestPlayers => 10;

    protected override Dictionary<string, string?> ExtraSettings
    {
        get
        {
            var settings = base.ExtraSettings;
            for (var i = 0; i < TestPlayers; i++)
                settings[$"Store:TestPlayerIds:{i}"] = (FirstTestPlayer + i).ToString(CultureInfo.InvariantCulture);
            return settings;
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("environment", "Production");
        builder.UseSetting("Jwt:Key", $"{Guid.NewGuid():N}{Guid.NewGuid():N}");
    }

    /// <summary>
    /// A guest whose id is on the list of Store:TestPlayerIds, from the last one down: SQLite numbers whoever comes
    /// next after the highest id, and that one must not be on the list.
    /// </summary>
    public async Task<HttpClient> TestPlayerAsync()
    {
        var player = new User
        {
            Id = FirstTestPlayer + Interlocked.Decrement(ref _testPlayersLeft), DeviceId = $"device-{Guid.NewGuid():N}", IsGuest = true,
            DisplayName = "Probadora", CreatedAtUtc = DateTime.UtcNow, Lives = 5, LivesUpdatedAtUtc = DateTime.UtcNow
        };
        await this.WithDbAsync(db =>
        {
            db.Users.Add(player);
            return db.SaveChangesAsync();
        });
        var client = CreateClient();
        var auth = await (await client.PostJson("/api/v1/auth/guest", new GuestRequest(player.DeviceId, null))).ReadAs<AuthResponse>();
        Assert.Equal(player.Id, auth.Profile.Id);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }
}

public sealed class NoTestPlayersApiFactory : ProductionApiFactory
{
    protected override int TestPlayers => 0;
}

public sealed class LivePayPalApiFactory : ProductionApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings => new(base.ExtraSettings) { ["PayPal:Mode"] = "live" };
}

/// <summary>
/// Play money (the sandbox of PayPal, a license tester of Google Play, the sandbox of the App Store) buys nothing on
/// the real server, except for the players of Store:TestPlayerIds.
/// </summary>
public class TestMoneyTests : IClassFixture<ProductionApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    private readonly ProductionApiFactory _factory;

    public TestMoneyTests(ProductionApiFactory factory) => _factory = factory;

    private FakePayPalGateway PayPal => (FakePayPalGateway)_factory.Services.GetRequiredService<IPayPalGateway>();

    private async Task<(HttpClient Client, long UserId)> GuestAsync()
    {
        var client = _factory.CreateClient();
        return (client, (await client.NewGuestAsync()).Profile.Id);
    }

    private static Task<HttpResponseMessage> OrderAsync(HttpClient client) =>
        client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(Coins300));

    private static Task<HttpResponseMessage> CaptureAsync(HttpClient client, string orderId) =>
        client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(orderId));

    private static Task<HttpResponseMessage> RedeemAsync(HttpClient client, StorePlatform platform, string transactionId, string receipt) =>
        client.PostJson("/api/v1/store/purchase", new PurchaseRequest(platform, Coins300, transactionId, receipt));

    private async Task AssertRefusedAsync(HttpClient client, HttpResponseMessage response, string? transactionId = null)
    {
        Assert.Equal((HttpStatusCode.Forbidden, "test_purchase"), (response.StatusCode, (await response.ReadProblemAsync()).Title));
        await AssertNothingCreditedAsync(client, transactionId);
    }

    private async Task AssertNothingCreditedAsync(HttpClient client, string? transactionId)
    {
        Assert.Equal(0, (await client.MeAsync()).Coins);
        Assert.False(await _factory.WithDbAsync(db => db.PurchaseReceipts.AnyAsync(r => r.TransactionId == transactionId)));
    }

    // ------------------------------------------------------------------ PayPal

    [Fact]
    public async Task ACommonPlayer_CannotOrderInTheSandboxOfPayPal()
    {
        var (client, _) = await GuestAsync();
        await AssertRefusedAsync(client, await OrderAsync(client));
    }

    [Fact]
    public async Task AnOrderOfTheSandbox_IsNotChargedToACommonPlayer()
    {
        var (client, userId) = await GuestAsync();
        var orderId = await PayPal.CreateOrderAsync(1.99m, "USD", "", $"{Coins300}|{userId}", default);

        await AssertRefusedAsync(client, await CaptureAsync(client, orderId));
        Assert.Null(PayPal.CaptureIdOf(orderId));
    }

    [Fact]
    public async Task TheNoticeOfASandboxPayment_CreditsNothingToACommonPlayer()
    {
        var (client, userId) = await GuestAsync();
        var captureId = $"CAP-{Guid.NewGuid():N}";
        var notice = await _factory.CreateClient().SendAsync(PayPalRefundTests.Webhook(JsonSerializer.Serialize(new
        {
            id = $"WH-{Guid.NewGuid():N}",
            event_type = "PAYMENT.CAPTURE.COMPLETED",
            resource_type = "capture",
            resource = new { id = captureId, custom_id = $"{Coins300}|{userId}", amount = new { currency_code = "USD", value = "1.99" } }
        })));

        Assert.Equal(HttpStatusCode.OK, notice.StatusCode); // anything else, and PayPal repeats it for three days
        await AssertNothingCreditedAsync(client, captureId);
    }

    [Fact]
    public async Task ATestPlayer_BuysInTheSandboxOfPayPal()
    {
        var client = await _factory.TestPlayerAsync();
        var order = await (await OrderAsync(client)).ReadAs<PayPalCreateOrderResponse>();
        Assert.Equal(300, (await (await CaptureAsync(client, order.OrderId)).ReadAs<PurchaseResponse>()).Profile.Coins);
    }

    [Fact]
    public async Task ThePageIsNotToldThatItIsASandbox()
    {
        using var config = JsonDocument.Parse(await _factory.CreateClient().GetStringAsync("/api/v1/paypal/config"));
        Assert.Equal(["enabled", "clientId", "currency"], config.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.True(config.RootElement.GetProperty("enabled").GetBoolean());
    }

    // ------------------------------------------------------------------ Google Play and the App Store

    [Fact]
    public async Task ALicenseTesterOfGooglePlay_GetsNothing_UnlessThePlayerIsOnTheList()
    {
        var (token, orderId) = ($"token-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
        var purchase = _factory.Google.Add(token, Coins300, orderId, purchaseType: 0);

        var (client, _) = await GuestAsync();
        await AssertRefusedAsync(client, await RedeemAsync(client, StorePlatform.GooglePlay, orderId, token), orderId);
        Assert.Equal(0, purchase.Acknowledgements);

        var redeemed = await RedeemAsync(await _factory.TestPlayerAsync(), StorePlatform.GooglePlay, orderId, token);
        Assert.Equal(300, (await redeemed.ReadAs<PurchaseResponse>()).Profile.Coins);
        Assert.Equal(1, purchase.Acknowledgements);
    }

    [Fact]
    public async Task ASandboxTransactionOfTheAppStore_GetsNothing_UnlessThePlayerIsOnTheList()
    {
        var transactionId = $"2{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}";
        _factory.Apple.Add(transactionId, Coins300, environment: "Sandbox");

        var (client, _) = await GuestAsync();
        await AssertRefusedAsync(client, await RedeemAsync(client, StorePlatform.AppStore, transactionId, ""), transactionId);

        var redeemed = await RedeemAsync(await _factory.TestPlayerAsync(), StorePlatform.AppStore, transactionId, "");
        Assert.Equal(300, (await redeemed.ReadAs<PurchaseResponse>()).Profile.Coins);
    }

    [Fact]
    public async Task ATestReceipt_GetsNothing_EvenIfTheServerWasLeftAcceptingThem()
    {
        var (client, _) = await GuestAsync();
        await AssertRefusedAsync(client, await client.BuyAsync(Coins300));
    }

    /// <summary>A promotion code (purchaseType 1) is given by the owner of the game on purpose.</summary>
    [Fact]
    public async Task RealPurchasesAndPromotionCodes_AreCredited()
    {
        var (client, _) = await GuestAsync();
        var coins = 0;
        foreach (int? type in new int?[] { null, 1 })
        {
            var (token, orderId) = ($"token-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
            _factory.Google.Add(token, Coins300, orderId, purchaseType: type);
            var redeemed = await RedeemAsync(client, StorePlatform.GooglePlay, orderId, token);
            Assert.Equal(coins += 300, (await redeemed.ReadAs<PurchaseResponse>()).Profile.Coins);
        }
        var transactionId = $"2{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}";
        _factory.Apple.Add(transactionId, Coins300);
        var apple = await RedeemAsync(client, StorePlatform.AppStore, transactionId, "");
        Assert.Equal(coins + 300, (await apple.ReadAs<PurchaseResponse>()).Profile.Coins);
    }
}

/// <summary>In development everybody can buy with play money, and it does not pass for a sale.</summary>
public class TestReceiptTests : IClassFixture<StoreApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    private readonly StoreApiFactory _factory;

    public TestReceiptTests(StoreApiFactory factory) => _factory = factory;

    private async Task<int> SalesAsync()
    {
        var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        return (await (await admin.GetAsync("/api/admin/stats")).ReadAs<AdminStatsDto>()).ReceiptsTotal;
    }

    private Task<bool> IsTestAsync(string transactionId) => _factory.WithDbAsync(db =>
        db.PurchaseReceipts.Where(r => r.TransactionId == transactionId).Select(r => r.IsTest).SingleAsync());

    [Fact]
    public async Task AReceiptSaysWhetherItWasPlayMoney_AndOnlyTheOthersAreSales()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var sales = await SalesAsync();
        async Task<string> RedeemAsync(StorePlatform platform, string transactionId, string receipt)
        {
            await (await client.PostJson("/api/v1/store/purchase", new PurchaseRequest(platform, Coins300, transactionId, receipt)))
                .ReadAs<PurchaseResponse>();
            return transactionId;
        }
        Task<string> GoogleAsync(int? purchaseType)
        {
            var (token, orderId) = ($"token-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
            _factory.Google.Add(token, Coins300, orderId, purchaseType: purchaseType);
            return RedeemAsync(StorePlatform.GooglePlay, orderId, token);
        }
        Task<string> AppleAsync(string environment)
        {
            var transactionId = $"2{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}";
            _factory.Apple.Add(transactionId, Coins300, environment: environment);
            return RedeemAsync(StorePlatform.AppStore, transactionId, "");
        }
        async Task<string> PayPalAsync()
        {
            var order = await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(Coins300)))
                .ReadAs<PayPalCreateOrderResponse>();
            await (await client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(order.OrderId))).ReadAs<PurchaseResponse>();
            return ((FakePayPalGateway)_factory.Services.GetRequiredService<IPayPalGateway>()).CaptureIdOf(order.OrderId)!;
        }

        Assert.True(await IsTestAsync(await RedeemAsync(StorePlatform.Test, PlayerActions.NewTransactionId(), "TEST-OK")));
        Assert.True(await IsTestAsync(await GoogleAsync(purchaseType: 0)));
        Assert.True(await IsTestAsync(await AppleAsync("Sandbox")));
        Assert.True(await IsTestAsync(await PayPalAsync()));
        Assert.False(await IsTestAsync(await GoogleAsync(purchaseType: null)));
        Assert.False(await IsTestAsync(await AppleAsync("Production")));

        Assert.Equal(sales + 2, await SalesAsync());
    }

    /// <summary>What the server refused leaves no receipt until the store voids it, and by then nothing says that it was play money.</summary>
    [Fact]
    public async Task WhatTheStoreVoids_IsNotASale_WhetherItWasCreditedOrNot()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var sales = await SalesAsync();
        var (token, credited) = ($"token-{Guid.NewGuid():N}", $"GPA.{Guid.NewGuid():N}");
        _factory.Google.Add(token, Coins300, credited);
        await (await client.PostJson("/api/v1/store/purchase", new PurchaseRequest(StorePlatform.GooglePlay, Coins300, credited, token)))
            .ReadAs<PurchaseResponse>();
        Assert.Equal(sales + 1, await SalesAsync());

        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<StoreService>();
        foreach (var orderId in new[] { credited, $"GPA.{Guid.NewGuid():N}" })
            await store.RevokeAsync(StorePlatform.GooglePlay, orderId, productId: null, recordIfUnknown: true, default);

        Assert.Equal(sales, await SalesAsync());
    }
}

public class PayPalModeTests
{
    private static async Task<bool> IsOfferedAsync(ApiFactory factory) =>
        (await (await factory.CreateClient().GetAsync("/api/v1/paypal/config")).ReadAs<PayPalConfigDto>()).Enabled;

    [Fact]
    public async Task ASandboxThatNobodyCanUse_IsNotOffered()
    {
        using var factory = new NoTestPlayersApiFactory();
        Assert.False(await IsOfferedAsync(factory));
    }

    [Fact]
    public async Task WithRealMoney_EverybodyCanBuy()
    {
        using var factory = new LivePayPalApiFactory();
        Assert.True(await IsOfferedAsync(factory));
        var client = factory.CreateClient();
        await client.NewGuestAsync();

        var order = await (await client.PostJson("/api/v1/paypal/create-order",
            new PayPalCreateOrderRequest("braintrain.coins.pack300"))).ReadAs<PayPalCreateOrderResponse>();
        var captured = await client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(order.OrderId));

        Assert.Equal(300, (await captured.ReadAs<PurchaseResponse>()).Profile.Coins);
        Assert.False(await factory.WithDbAsync(db => db.PurchaseReceipts.Select(r => r.IsTest).SingleAsync()));
    }
}
