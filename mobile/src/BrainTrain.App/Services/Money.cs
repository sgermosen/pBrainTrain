using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
#if ADMOB
using Plugin.MauiMtAdmob;
#endif

namespace BrainTrain.App.Services;

/// <summary>What the game lives on (GameMoney, in BrainTrain.App.csproj). With it switched off nothing of this folder is compiled.</summary>
internal static class Money
{
    public static void UseGameMoney(this MauiAppBuilder builder)
    {
        var services = builder.Services;
        services.AddSingleton<IAppPreferences, MauiPreferences>();

#if ADMOB
        builder.UseMauiMTAdmob();
        services.AddSingleton<IAdService, AdMobAdService>();
#else
        services.AddSingleton<IAdService, NoAdsService>();
#endif

#if GAME_SHOP && (IOS || MACCATALYST)
        // A transaction is finished only when the page has given what was bought (see StorePurchaser). It must be set
        // before anything touches CrossInAppBilling.
        Plugin.InAppBilling.InAppBillingImplementation.FinishAllTransactions = false;
#endif
#if GAME_SHOP && DEBUG && !STORE_BILLING
        services.AddSingleton<IPlatformPurchaser, SandboxPurchaser>();
#elif GAME_SHOP
        services.AddSingleton<IPlatformPurchaser, StorePurchaser>();
#endif
#if ANDROID
        services.AddSingleton<IStoreAges, PlayAges>();
#endif

        services.AddSingleton(sp => new GameBooth(
            sp.GetService<IPlatformPurchaser>(),
            sp.GetRequiredService<IAdService>(),
            sp.GetRequiredService<ProgressKeeper>(),
            sp.GetRequiredService<IAppPreferences>(),
            MainThread.BeginInvokeOnMainThread,
            ages: sp.GetService<IStoreAges>()));
    }
}
