#if DEBUG
using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Core.Tests.Host;

namespace BrainTrain.App.Core.Tests;

/// <summary>The made-up store of a Debug build: for the game it has to behave as a real one.</summary>
public class SandboxPurchaserTests : ProgressFolder
{
    private readonly InMemoryPreferences _phone = new();

    /// <summary>The store as the next start of the app finds it.</summary>
    private SandboxPurchaser Store => new(_phone);

    [Fact]
    public async Task Prices_say_that_they_are_a_test()
    {
        var prices = await Store.GetLocalizedPricesAsync(["coins_300", "coins_1000", "golden_ticket", "braintrain.coins.pack300"]);
        Assert.Equal(["coins_300", "coins_1000", "golden_ticket"], prices.Keys);
        Assert.Equal(["US$0.99 (prueba)", "US$2.99 (prueba)", "US$2.99 (prueba)"], prices.Values);
    }

    [Fact]
    public async Task What_is_used_up_stays_open_until_it_is_closed_and_can_be_bought_again()
    {
        var purchase = Assert.IsType<PlatformPurchase>(await Store.BuyAsync("coins_300"));
        Assert.Equal([purchase], await Store.GetPurchasesAsync(restore: false));
        Assert.Equal(PurchaseFailure.AlreadyOwned,
            (await Assert.ThrowsAsync<PurchaseFailedException>(() => Store.BuyAsync("coins_300"))).Reason);

        await Store.FinalizeAsync(purchase);
        Assert.Empty(await Store.GetPurchasesAsync(restore: true));
        Assert.NotEqual(purchase.TransactionId, (await Store.BuyAsync("coins_300"))!.TransactionId);
    }

    [Fact]
    public async Task What_is_owned_for_good_is_found_again()
    {
        var purchase = (await Store.BuyAsync("golden_ticket"))!;
        await Store.AcknowledgeAsync(purchase);
        Assert.Equal([purchase with { IsAcknowledged = true }], await Store.GetPurchasesAsync(restore: true));
        await Assert.ThrowsAsync<PurchaseFailedException>(() => Store.BuyAsync("golden_ticket"));
    }

    [Fact]
    public async Task The_old_pages_buy_as_they_did()
    {
        var first = (await Store.BuyAsync("braintrain.coins.pack300"))!;
        var second = (await Store.BuyAsync("braintrain.coins.pack300"))!;
        Assert.Equal((StorePlatforms.Test, "TEST-OK", "braintrain.coins.pack300"), (first.Platform, first.Receipt, first.ProductId));
        Assert.NotEqual(first.TransactionId, second.TransactionId);
        await Store.FinalizeAsync(first);
        Assert.Empty(await Store.GetUnfinishedPurchasesAsync());
        Assert.Empty(await Store.GetLocalizedPricesAsync(["braintrain.coins.pack300"]));
    }

    /// <summary>A whole life of the game in a Debug build, with nothing behind it.</summary>
    [Fact]
    public void The_game_can_be_tried_without_a_server_and_without_a_store()
    {
        var phone = new Phone();
        var progress = new ProgressKeeper(new ProgressFiles(Folder));
        var saves = 0;
        var page = Begin();
        page.Receive("""{"t":"age","band":"adult"}""");
        foreach (var product in new[] { "coins_300", "golden_ticket" })
        {
            page.Receive($$"""{"t":"buy","product":"{{product}}"}""");
            Until(() => phone.Told.Contains(HostMessage.Sold(product, "done")));
        }
        Give(page, "coins_300", "golden_ticket");

        // The app starts again: only what is owned for good is still there.
        page = Begin();
        Give(page, "golden_ticket");
        page.Receive("""{"t":"age","band":"adult"}""");
        page.Receive("""{"t":"restore"}""");
        Until(() => phone.Told.Contains(HostMessage.Restored(1)));
        Assert.True(progress.Flush(Patience));

        GameBridge Begin()
        {
            phone.Told.Clear();
            var bridge = new GameBridge(phone, progress, phone.OnUi, "android", "1.0.0", new GameBooth(Store, new NoAdsService(), progress, new InMemoryPreferences(), phone.OnMainThread));
            bridge.Receive("""{"t":"hello"}""");
            bridge.Receive("""{"t":"stock","once":["golden_ticket"],"many":["coins_300","coins_1000"]}""");
            Until(() => phone.Told.Exists(message => message.Contains("(prueba)")));
            return bridge;
        }

        void Give(GameBridge bridge, params string[] products)
        {
            foreach (var product in products)
            {
                Until(() => phone.Told.Exists(message => message.StartsWith($$"""{"t":"bought","product":"{{product}}",""")));
                var receipt = phone.Told.Find(message => message.Contains($"\"{product}\",\"receipt\""))!.Split('"')[^2];
                bridge.Receive($$"""{"t":"save","data":"{\"saves\":{{++saves}},\"receipts\":[\"{{receipt}}\"]}"}""");
                bridge.Receive($$"""{"t":"granted","receipt":"{{receipt}}"}""");
            }
            Until(() => Store.GetPurchasesAsync(false).Result is [{ ProductId: "golden_ticket", IsAcknowledged: true }]);
        }

        void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(() => { phone.RunUi(); return done(); }, Patience));
    }
}
#endif
