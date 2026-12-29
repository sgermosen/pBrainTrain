using System.Net;
using System.Text.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>
/// Between the charge at PayPal and the credit here anything can fail. Whatever was charged is credited in the end,
/// once, and what could never be credited is not charged.
/// </summary>
public class PayPalCreditTests : IClassFixture<ApiFactory>
{
    private const string Coins300 = "braintrain.coins.pack300";
    private const decimal Price = 1.99m;

    private readonly ApiFactory _factory;

    public PayPalCreditTests(ApiFactory factory) => _factory = factory;

    private FakePayPalGateway PayPal => (FakePayPalGateway)_factory.Services.GetRequiredService<IPayPalGateway>();

    private async Task<(HttpClient Client, long UserId)> GuestAsync()
    {
        var client = _factory.CreateClient();
        return (client, (await client.NewGuestAsync()).Profile.Id);
    }

    private async Task<(HttpClient Client, long UserId, string OrderId)> ApprovedOrderAsync(string productId = Coins300)
    {
        var (client, userId) = await GuestAsync();
        var order = await (await client.PostJson("/api/v1/paypal/create-order", new PayPalCreateOrderRequest(productId)))
            .ReadAs<PayPalCreateOrderResponse>();
        return (client, userId, order.OrderId);
    }

    private static Task<HttpResponseMessage> CaptureAsync(HttpClient client, string orderId, CancellationToken ct = default) =>
        client.PostJson("/api/v1/paypal/capture", new PayPalCaptureRequest(orderId), ct);

    /// <summary>A notice about a capture, signed by PayPal.</summary>
    private Task<HttpResponseMessage> NoticeAsync(
        string type, string captureId, string? customId, decimal amount = Price, string currency = "USD")
    {
        var resource = new Dictionary<string, object>
        {
            ["id"] = captureId,
            ["status"] = type["PAYMENT.CAPTURE.".Length..],
            ["amount"] = new { currency_code = currency, value = amount.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["final_capture"] = true
        };
        if (customId is not null)
            resource["custom_id"] = customId;
        return SendAsync(new { id = $"WH-{Guid.NewGuid():N}", event_type = type, resource_type = "capture", resource });
    }

    /// <summary>A refund, whose notice says which capture it is of but not what was sold.</summary>
    private Task<HttpResponseMessage> RefundNoticeAsync(string captureId) => SendAsync(new
    {
        id = $"WH-{Guid.NewGuid():N}",
        event_type = "PAYMENT.CAPTURE.REFUNDED",
        resource_type = "refund",
        resource = new
        {
            id = $"RF-{Guid.NewGuid():N}",
            links = new[] { new { rel = "up", href = $"https://api.sandbox.paypal.com/v2/payments/captures/{captureId}" } }
        }
    });

    private Task<HttpResponseMessage> SendAsync(object notice) =>
        _factory.CreateClient().SendAsync(PayPalRefundTests.Webhook(JsonSerializer.Serialize(notice)));

    private Task<List<PurchaseReceipt>> ReceiptsAsync(string captureId) =>
        _factory.WithDbAsync(db => db.PurchaseReceipts.AsNoTracking().Where(r => r.TransactionId == captureId).ToListAsync());

    private async Task AssertCreditedOnceAsync(HttpClient client, string orderId)
    {
        Assert.Equal(300, (await client.MeAsync()).Coins);
        Assert.Null(Assert.Single(await ReceiptsAsync(PayPal.CaptureIdOf(orderId)!)).RefundedAtUtc);
    }

    private static async Task AssertProblemAsync(HttpStatusCode status, string title, HttpResponseMessage response) =>
        Assert.Equal((status, title), (response.StatusCode, (await response.ReadProblemAsync()).Title));

    // ------------------------------------------------------------------ charged and not credited yet

    [Fact]
    public async Task ACreditThatCouldNotBeSaved_IsMadeByTheNoticeOfThePayment()
    {
        var (client, userId, orderId) = await ApprovedOrderAsync();
        var failed = await _factory.Probe.WithFailingReceiptsAsync(() => CaptureAsync(client, orderId));
        await AssertProblemAsync(HttpStatusCode.Conflict, "try_again", failed);
        Assert.Equal(0, (await client.MeAsync()).Coins);

        var notice = await NoticeAsync("PAYMENT.CAPTURE.COMPLETED", PayPal.CaptureIdOf(orderId)!, $"{Coins300}|{userId}");
        Assert.Equal(HttpStatusCode.OK, notice.StatusCode);
        await AssertCreditedOnceAsync(client, orderId);

        // The page sends the same order again when it can, and gets what was credited meanwhile.
        var again = await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        Assert.Equal((300, 300), (again.CoinsGranted, again.Profile.Coins));
        await AssertCreditedOnceAsync(client, orderId);
    }

    [Fact]
    public async Task APaymentThatPayPalHolds_IsCreditedWhenItCompletes()
    {
        var (client, userId, orderId) = await ApprovedOrderAsync();
        PayPal.HoldsPayments = true;
        await AssertProblemAsync(HttpStatusCode.Conflict, "paypal_pending", await CaptureAsync(client, orderId));
        await AssertProblemAsync(HttpStatusCode.Conflict, "paypal_pending", await CaptureAsync(client, orderId)); // the page asks again
        PayPal.HoldsPayments = false;
        Assert.Equal(0, (await client.MeAsync()).Coins);
        Assert.Empty(await ReceiptsAsync(PayPal.CaptureIdOf(orderId)!));

        PayPal.Complete(orderId);
        await NoticeAsync("PAYMENT.CAPTURE.COMPLETED", PayPal.CaptureIdOf(orderId)!, $"{Coins300}|{userId}");
        await AssertCreditedOnceAsync(client, orderId);

        await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        await AssertCreditedOnceAsync(client, orderId);
    }

    [Fact]
    public async Task ANoticeThatCouldNotBeSaved_IsSentAgainByPayPal()
    {
        var (client, userId, orderId) = await ApprovedOrderAsync();
        await _factory.Probe.WithFailingReceiptsAsync(() => CaptureAsync(client, orderId));
        Task<HttpResponseMessage> PaidAsync() =>
            NoticeAsync("PAYMENT.CAPTURE.COMPLETED", PayPal.CaptureIdOf(orderId)!, $"{Coins300}|{userId}");

        var failed = await _factory.Probe.WithFailingReceiptsAsync(PaidAsync);
        Assert.False(failed.IsSuccessStatusCode); // PayPal repeats what is not answered with a 2xx

        Assert.Equal(HttpStatusCode.OK, (await PaidAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PaidAsync()).StatusCode);
        await AssertCreditedOnceAsync(client, orderId);
    }

    [Fact]
    public async Task ABrowserThatLeavesDuringTheCapture_DoesNotLoseThePurchase()
    {
        var (client, _, orderId) = await ApprovedOrderAsync();
        using var browser = new CancellationTokenSource();
        PayPal.OnCaptured = _ => browser.CancelAsync();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CaptureAsync(client, orderId, browser.Token));
        }
        finally
        {
            PayPal.OnCaptured = null;
        }

        var captureId = PayPal.CaptureIdOf(orderId)!;
        for (var i = 0; i < 100 && (await ReceiptsAsync(captureId)).Count == 0; i++)
            await Task.Delay(50);
        await AssertCreditedOnceAsync(client, orderId);
    }

    [Fact]
    public async Task WhilePayPalDoesNotAnswer_TheSameOrderCanBeSentAgain()
    {
        var (client, _, orderId) = await ApprovedOrderAsync();
        try
        {
            PayPal.Offline = true;
            await AssertProblemAsync(HttpStatusCode.BadGateway, "paypal_unavailable", await CaptureAsync(client, orderId));
            (PayPal.Offline, PayPal.CapturesDown) = (false, true); // a 5xx: it may have been charged all the same
            await AssertProblemAsync(HttpStatusCode.BadGateway, "paypal_unavailable", await CaptureAsync(client, orderId));
        }
        finally
        {
            (PayPal.Offline, PayPal.CapturesDown) = (false, false);
        }

        await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        await AssertCreditedOnceAsync(client, orderId);
    }

    [Fact]
    public async Task AChargeThatPayPalDoesNotShowYet_IsNotGivenUpForLost()
    {
        var (client, _, orderId) = await ApprovedOrderAsync();
        await PayPal.CaptureOrderAsync(orderId, default); // charged, and the answer never got here
        PayPal.ShowsOldOrders = true;
        try
        {
            await AssertProblemAsync(HttpStatusCode.BadGateway, "paypal_unavailable", await CaptureAsync(client, orderId));
        }
        finally
        {
            PayPal.ShowsOldOrders = false;
        }

        await (await CaptureAsync(client, orderId)).ReadAs<PurchaseResponse>();
        await AssertCreditedOnceAsync(client, orderId);
    }

    // ------------------------------------------------------------------ what is not charged

    [Theory]
    [InlineData("0.01", "USD", Coins300, HttpStatusCode.PaymentRequired, "amount_mismatch")]
    [InlineData("1.99", "DOP", Coins300, HttpStatusCode.PaymentRequired, "amount_mismatch")]
    [InlineData("1.99", "USD", "braintrain.never.sold", HttpStatusCode.BadRequest, "unknown_product")]
    public async Task AnOrderThatPaysNoProduct_IsRefusedWithoutChargingIt(
        string amount, string currency, string productId, HttpStatusCode status, string title)
    {
        var (client, userId) = await GuestAsync();
        var orderId = await PayPal.CreateOrderAsync(
            decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), currency, "", $"{productId}|{userId}", default);

        await AssertProblemAsync(status, title, await CaptureAsync(client, orderId));
        Assert.Null(PayPal.CaptureIdOf(orderId));
    }

    [Fact]
    public async Task ADeletedAccountWhosePageIsStillOpen_IsNotCharged()
    {
        var (client, _, orderId) = await ApprovedOrderAsync();
        Assert.True((await client.PostJson("/api/v1/me/delete", new DeleteAccountRequest(null))).IsSuccessStatusCode);

        await AssertProblemAsync(HttpStatusCode.Unauthorized, "user_not_found", await CaptureAsync(client, orderId));
        Assert.Null(PayPal.CaptureIdOf(orderId));
    }

    [Fact]
    public async Task AnOrderMadeCheaperWhileItIsBeingCharged_IsNotCredited()
    {
        var (client, _, orderId) = await ApprovedOrderAsync();
        PayPal.OnCaptured = _ =>
        {
            PayPal.Reprice(orderId, 0.01m);
            return Task.CompletedTask;
        };
        HttpResponseMessage captured;
        try
        {
            captured = await CaptureAsync(client, orderId);
        }
        finally
        {
            PayPal.OnCaptured = null;
        }

        await AssertProblemAsync(HttpStatusCode.PaymentRequired, "amount_mismatch", captured);
        Assert.Equal(0, (await client.MeAsync()).Coins);
        Assert.Empty(await ReceiptsAsync(PayPal.CaptureIdOf(orderId)!));
    }

    // ------------------------------------------------------------------ notices

    [Fact]
    public async Task APaymentThatIsNotForAPlayer_IsAcceptedWithoutCreditingAnything()
    {
        var (client, userId) = await GuestAsync();
        var (gone, goneId) = await GuestAsync();
        Assert.True((await gone.PostJson("/api/v1/me/delete", new DeleteAccountRequest(null))).IsSuccessStatusCode);

        var captures = new List<string>();
        async Task AssertIgnoredAsync(string? customId, decimal amount = Price, string currency = "USD")
        {
            captures.Add($"CAP-{Guid.NewGuid():N}");
            var notice = await NoticeAsync("PAYMENT.CAPTURE.COMPLETED", captures[^1], customId, amount, currency);
            Assert.Equal(HttpStatusCode.OK, notice.StatusCode); // anything else, and PayPal repeats it for three days
        }
        await AssertIgnoredAsync(null);
        await AssertIgnoredAsync("invoice 88");
        await AssertIgnoredAsync($"braintrain.never.sold|{userId}");
        await AssertIgnoredAsync($"{Coins300}|{userId}", amount: 0.01m);
        await AssertIgnoredAsync($"{Coins300}|{userId}", currency: "DOP");
        await AssertIgnoredAsync($"{Coins300}|{goneId}");

        Assert.Equal(0, (await client.MeAsync()).Coins);
        foreach (var capture in captures)
            Assert.Empty(await ReceiptsAsync(capture));
    }

    [Fact]
    public async Task ADenialThatArrivesBeforeTheCredit_StopsIt()
    {
        var (client, userId, orderId) = await ApprovedOrderAsync();
        PayPal.OnCaptured = async captureId => Assert.Equal(HttpStatusCode.OK,
            (await NoticeAsync("PAYMENT.CAPTURE.DENIED", captureId, $"{Coins300}|{userId}")).StatusCode);
        HttpResponseMessage captured;
        try
        {
            captured = await CaptureAsync(client, orderId);
        }
        finally
        {
            PayPal.OnCaptured = null;
        }

        await AssertProblemAsync(HttpStatusCode.Conflict, "duplicate_receipt", captured);
        Assert.Equal(0, (await client.MeAsync()).Coins);
        Assert.NotNull(Assert.Single(await ReceiptsAsync(PayPal.CaptureIdOf(orderId)!)).RefundedAtUtc);
    }

    [Fact]
    public async Task ARefundThatArrivesBeforeTheNoticeOfThePayment_LeavesNothingToCredit()
    {
        var (client, userId, orderId) = await ApprovedOrderAsync();
        await _factory.Probe.WithFailingReceiptsAsync(() => CaptureAsync(client, orderId));
        var captureId = PayPal.CaptureIdOf(orderId)!;

        Assert.Equal(HttpStatusCode.OK, (await RefundNoticeAsync(captureId)).StatusCode);
        var paid = await NoticeAsync("PAYMENT.CAPTURE.COMPLETED", captureId, $"{Coins300}|{userId}");

        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        Assert.Equal(0, (await client.MeAsync()).Coins);
        await AssertProblemAsync(HttpStatusCode.Conflict, "duplicate_receipt", await CaptureAsync(client, orderId));
    }
}
