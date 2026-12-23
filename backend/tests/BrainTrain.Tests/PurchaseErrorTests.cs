using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Tests;

/// <summary>
/// On 409 duplicate_receipt the app closes the purchase in the store and never sends it again, so
/// that answer is only for a receipt that is really stored. Any other database error has to leave the
/// purchase open.
/// </summary>
public class PurchaseErrorTests : IClassFixture<ApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";

    private readonly ApiFactory _factory;

    public PurchaseErrorTests(ApiFactory factory) => _factory = factory;

    private static bool StoresAReceipt(DbContext db) =>
        db.ChangeTracker.Entries<PurchaseReceipt>().Any(e => e.State == EntityState.Added);

    /// <summary>Runs the request with a database that fails every time a receipt is about to be stored.</summary>
    private async Task<HttpResponseMessage> WithFailingReceiptsAsync(Func<Task<HttpResponseMessage>> request)
    {
        _factory.Probe.OnSaving = db => StoresAReceipt(db)
            ? throw new DbUpdateException("The disk is full (simulated).", new IOException("No space left on device"))
            : Task.CompletedTask;
        try
        {
            return await request();
        }
        finally
        {
            _factory.Probe.OnSaving = null;
        }
    }

    private Task<int> ReceiptsAsync(long userId) =>
        _factory.WithDbAsync(db => db.PurchaseReceipts.CountAsync(r => r.UserId == userId));

    private async Task AssertCanBeSentAgainAsync(HttpResponseMessage failed, HttpClient client, long userId)
    {
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        Assert.Equal("try_again", (await failed.ReadProblemAsync()).Title);
        Assert.NotNull(failed.Headers.RetryAfter);
        Assert.Equal(0, await ReceiptsAsync(userId));
        Assert.Equal(0, (await client.MeAsync()).Coins);
    }

    [Fact]
    public async Task StorePurchase_StaysOpen_AndIsCreditedWhenItIsSentAgain()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        var transaction = PlayerActions.NewTransactionId();

        var failed = await WithFailingReceiptsAsync(() => client.BuyAsync(Coins300, transaction));
        await AssertCanBeSentAgainAsync(failed, client, userId);

        var retried = await (await client.BuyAsync(Coins300, transaction)).ReadAs<PurchaseResponse>();
        Assert.Equal((300, 300), (retried.CoinsGranted, retried.Profile.Coins));

        // Now the receipt does exist: this is the duplicate that lets the app close the purchase.
        var duplicate = await client.BuyAsync(Coins300, transaction);
        Assert.Equal("duplicate_receipt", (await duplicate.ReadProblemAsync()).Title);
        Assert.Equal(1, await ReceiptsAsync(userId));
    }

    [Fact]
    public async Task PayPalCapture_IsCreditedWhenItIsSentAgain()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        var order = await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(Coins300)))
            .ReadAs<PayPalCreateOrderResponse>();
        Task<HttpResponseMessage> CaptureAsync() =>
            client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(order.OrderId));

        var failed = await WithFailingReceiptsAsync(CaptureAsync);
        await AssertCanBeSentAgainAsync(failed, client, userId);

        var retried = await (await CaptureAsync()).ReadAs<PurchaseResponse>();
        Assert.Equal((300, 300), (retried.CoinsGranted, retried.Profile.Coins));
        Assert.Equal(1, await ReceiptsAsync(userId));
    }

    /// <summary>A real constraint error instead of a simulated one: the player of the receipt no longer exists.</summary>
    [Fact]
    public async Task PurchaseOfAnAccountDeletedMeanwhile_IsNotADuplicate()
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;
        _factory.Probe.OnSaving = async db =>
        {
            if (StoresAReceipt(db))
                await _factory.WithDbAsync(other => other.Users.Where(u => u.Id == userId).ExecuteDeleteAsync());
        };

        var transaction = PlayerActions.NewTransactionId();
        HttpResponseMessage response;
        try
        {
            response = await client.BuyAsync(Coins300, transaction);
        }
        finally
        {
            _factory.Probe.OnSaving = null;
        }

        Assert.False(response.IsSuccessStatusCode);
        Assert.NotEqual("duplicate_receipt", (await response.ReadProblemAsync()).Title);
        Assert.Equal("user_not_found", (await (await client.BuyAsync(Coins300, transaction)).ReadProblemAsync()).Title);
    }
}
