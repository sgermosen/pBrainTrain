using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.App.Host;
using BrainTrain.App.Pages;
using BrainTrain.App.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
#if ADMOB
using Plugin.MauiMtAdmob;
#endif

namespace BrainTrain.App;

public static class MauiProgram
{
    /// <summary>
    /// URL base de la API, fijada al compilar con la propiedad MSBuild ApiBaseUrl
    /// (<c>-p:ApiBaseUrl=https://api.midominio.com/</c>). En Debug: 10.0.2.2 en el emulador
    /// Android (la máquina host) y localhost en iOS/Mac. Ver BrainTrain.App.csproj.
    /// </summary>
    public static readonly Uri ApiBaseUrl = ApiEndpoint.NormalizeBaseUrl(BuildConfig.ApiBaseUrl);

    public static MauiApp CreateMauiApp()
    {
        // Idioma de la UI (es/en/pt) elegido en Ajustes.
        BrainTrain.App.Core.L.SetLanguage(Preferences.Get(BrainTrain.App.Core.L.PrefKey, "es"));

#if IOS || MACCATALYST
        // A transaction is finished only when what was bought has been given: by the server to the old pages, by the page
        // in the game (see StorePurchaser). It must be set before anything touches CrossInAppBilling.
        Plugin.InAppBilling.InAppBillingImplementation.FinishAllTransactions = false;
#endif

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
#if ADMOB
            .UseMauiMTAdmob()
#endif
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            })
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<GameWebView, GameWebViewHandler>())
            .ConfigureLifecycleEvents(events =>
            {
#if IOS || MACCATALYST
                events.AddiOS(ios => ios
                    // Avisos visibles también con la app abierta (recordatorio diario y push).
                    .FinishedLaunching((_, _) =>
                    {
                        AppleNotifications.ShowWhileInForeground();
                        return true;
                    })
                    // braintrain://duel/{CODE} (CFBundleURLTypes del Info.plist). En Android: MainActivity.
                    .OpenUrl((_, url, _) => DeepLinkRouter.Open(url.AbsoluteString)));
#endif
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var services = builder.Services;

        // ---------- The game ----------
        // It starts to read the progress as soon as it exists, while the web view gets ready.
        services.AddSingleton(_ => new ProgressKeeper(
            new ProgressFiles(Path.Combine(FileSystem.AppDataDirectory, "progress")),
            e => System.Diagnostics.Debug.WriteLine($"[Game] Could not save the progress: {e.Message}")));
        services.AddSingleton(sp => new GameBooth(
            BuildConfig.GameShop ? sp.GetRequiredService<IPlatformPurchaser>() : null,
            sp.GetRequiredService<IAdService>(),
            sp.GetRequiredService<ProgressKeeper>(),
            sp.GetRequiredService<IAppPreferences>(),
            MainThread.BeginInvokeOnMainThread));
        services.AddTransient(sp => new GamePage(
            sp.GetRequiredService<ProgressKeeper>(),
            sp.GetRequiredService<IShareService>(),
            sp.GetRequiredService<AppLinks>(),
            sp.GetRequiredService<ILinkOpener>(),
            BuildConfig.GameMoney ? sp.GetRequiredService<GameBooth>() : null));

        // ---------- Núcleo ----------
        services.AddSingleton<ITokenStore, SecureStorageTokenStore>();
        services.AddSingleton(sp => new ApiClient(
            new HttpClient(CreateApiHandler()) { BaseAddress = ApiBaseUrl, Timeout = TimeSpan.FromSeconds(20) },
            sp.GetRequiredService<ITokenStore>()));
        services.AddSingleton<GameFlow>();
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<IAppPreferences, MauiPreferences>();
        // Identificador del invitado en las preferencias; rota al salir de una cuenta con email (A4).
        services.AddSingleton<IDeviceIdentity>(sp => new DeviceIdentity(sp.GetRequiredService<IAppPreferences>()));
        // Imágenes del repaso en disco para verlas sin conexión (D3).
        services.AddSingleton(_ => new PracticeImageCache(Path.Combine(FileSystem.CacheDirectory, "practice-images")));
        // Cerrar sesión y borrar la cuenta (D1): API + limpieza de lo que la cuenta dejó en el teléfono.
        services.AddSingleton<AccountSession>();
        // Páginas web: portal de compras con el código de la app y política de privacidad (-p:PrivacyUrl=...).
        services.AddSingleton(new AppLinks(ApiBaseUrl, BuildConfig.PrivacyUrl, BuildConfig.WebStoreLink));
        services.AddSingleton<ILinkOpener, MauiLinkOpener>();
        services.AddSingleton<IClipboardService, MauiClipboard>();
        // Recordatorio diario local: AlarmManager en Android, UNUserNotificationCenter en iOS / Mac.
#if ANDROID
        services.AddSingleton<IReminderScheduler, BrainTrain.App.Platforms.Android.AndroidReminderScheduler>();
#else
        services.AddSingleton<IReminderScheduler, AppleReminderScheduler>();
#endif
        // Push: FCM en Android (solo compilado con google-services.json), APNs nativo en iOS.
#if ANDROID && FCM
        services.AddSingleton<IPushService, BrainTrain.App.Platforms.Android.FcmPushService>();
#elif IOS && APNS
        services.AddSingleton<IPushService, ApnsPushService>();
#else
        services.AddSingleton<IPushService, NoPushService>();
#endif
        services.AddSingleton<PushRegistration>();
        // Enlaces: braintrain://duel/{CODE} que abre Duelos y los enlaces que acompañan lo compartido.
        services.AddSingleton<DuelInviteInbox>();
        services.AddSingleton(new ShareLinks(ApiBaseUrl, BuildConfig.StoreUrl));
        // Purchases: Google Play Billing / StoreKit 2. In Debug, a made-up store (for the old pages, with a backend that
        // has Store:AllowTestReceipts), unless it is built with -p:UseStoreBilling=true.
#if DEBUG && !STORE_BILLING
        services.AddSingleton<IPlatformPurchaser, SandboxPurchaser>();
#else
        services.AddSingleton<IPlatformPurchaser, StorePurchaser>();
#endif
        services.AddSingleton<PurchaseRedeemer>();

        // Anuncios: AdMob cuando la app se compiló con App ID (en Debug, los IDs de prueba de Google).
        // Sin App ID: en Debug, anuncios simulados; en Release, ninguno.
#if ADMOB
        services.AddSingleton<IAdService, AdMobAdService>();
#elif DEBUG
        services.AddSingleton<IAdService, SandboxAdService>();
#else
        services.AddSingleton<IAdService, NoAdsService>();
#endif
        // Audio de la sección Enfoque (loops procedurales locales).
        services.AddSingleton(Plugin.Maui.Audio.AudioManager.Current);
        services.AddSingleton<IFocusAudioPlayer, FocusAudioPlayer>();
        services.AddSingleton<IShareService, MauiShareService>();
        services.AddSingleton<IHaptics, MauiHaptics>();
        services.AddSingleton<ISfxPlayer, MauiSfxPlayer>();

        // ---------- ViewModels ----------
        services.AddTransient<OnboardingViewModel>();
        services.AddTransient<AuthViewModel>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<QuizViewModel>();
        services.AddTransient<ResultsViewModel>();
        services.AddTransient<ProfileViewModel>();
        services.AddTransient<AchievementsViewModel>();
        services.AddTransient<LeaderboardViewModel>();
        services.AddTransient<StoreViewModel>();
        services.AddTransient<WebStoreViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<TrainingViewModel>();
        services.AddTransient<Game2048ViewModel>();
        services.AddTransient<MathSprintViewModel>();
        services.AddTransient<WordSearchViewModel>();
        services.AddTransient<MemoryPairsViewModel>();
        services.AddTransient<SimonViewModel>();
        services.AddTransient<SpotDiffViewModel>();
        services.AddTransient<RubikGuideViewModel>();
        services.AddTransient<DuelsViewModel>();
        services.AddTransient<PracticeViewModel>();
        services.AddTransient<StroopViewModel>();
        services.AddTransient<ChainCalcViewModel>();
        services.AddTransient<NBackViewModel>();
        services.AddTransient<FocusHubViewModel>();
        services.AddTransient<FocusTimerViewModel>();
        services.AddTransient<BreathingViewModel>();

        // ---------- Páginas ----------
        services.AddTransient<OnboardingPage>();
        services.AddTransient<AuthPage>();
        services.AddTransient<HomePage>();
        services.AddTransient<QuizPage>();
        services.AddTransient<ResultsPage>();
        services.AddTransient<ProfilePage>();
        services.AddTransient<AchievementsPage>();
        services.AddTransient<LeaderboardPage>();
        services.AddTransient<StorePage>();
        services.AddTransient<WebStorePage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<TrainingPage>();
        services.AddTransient<Game2048Page>();
        services.AddTransient<MathSprintPage>();
        services.AddTransient<WordSearchPage>();
        services.AddTransient<MemoryPairsPage>();
        services.AddTransient<SimonPage>();
        services.AddTransient<SpotDiffPage>();
        services.AddTransient<RubikGuidePage>();
        services.AddTransient<DuelsPage>();
        services.AddTransient<PracticePage>();
        services.AddTransient<StroopPage>();
        services.AddTransient<ChainCalcPage>();
        services.AddTransient<NBackPage>();
        services.AddTransient<FocusPage>();
        services.AddTransient<FocusTimerPage>();
        services.AddTransient<BreathingPage>();
        services.AddTransient<FocusSciencePage>();

        return builder.Build();
    }

    /// <summary>In Debug the API runs on the developer's own machine: a proxy set on the device must not get in the way.</summary>
    private static HttpClientHandler CreateApiHandler() => new()
    {
#if DEBUG
        UseProxy = false,
#endif
    };
}
