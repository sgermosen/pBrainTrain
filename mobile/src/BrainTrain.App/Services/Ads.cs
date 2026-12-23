using BrainTrain.App.Core;
#if ADMOB
using Plugin.MauiMtAdmob;
using Plugin.MauiMtAdmob.Controls;
using Plugin.MauiMtAdmob.Extra;
#endif

namespace BrainTrain.App.Services;

/// <summary>Banner de AdMob para el pie de Home.</summary>
public static class AdBanner
{
    /// <summary>Banner adaptativo anclado; null si la app se compiló sin AdMob o sin unidad banner.</summary>
    public static View? Create()
    {
#if ADMOB
        return BuildConfig.AdMobBannerId.Length == 0
            ? null
            : new MTAdView { AdsId = BuildConfig.AdMobBannerId, AdSize = BannerSize.AnchoredAdaptive };
#else
        return null;
#endif
    }
}

#if ADMOB
/// <summary>AdMob for an app that children use.</summary>
public static class AdMobSetup
{
#if ANDROID
    private static WeakReference<MauiAppCompatActivity>? s_startedOn;
#else
    private static bool s_started;
#endif

    /// <summary>
    /// Starts the SDK, before the first old page opens and not with the app: it talks to Google's servers, and the game
    /// has no ads. On Android it holds on to the activity, so a new activity needs it again.
    /// </summary>
    public static void Start()
    {
#if ANDROID
        if (Platform.CurrentActivity is not MauiAppCompatActivity activity || (s_startedOn?.TryGetTarget(out var last) == true && last == activity))
            return;
        s_startedOn = new(activity);
        ApplyChildDirectedSettings();
        CrossMauiMTAdmob.Current.Init(activity, BuildConfig.AdMobAppId,
            license: License,
            tagForUnderAgeOfConsent: true,
            initialiseConsentAtStartup: ConsentAvailable,
            debugMode: DebugMode);
#else
        if (s_started)
            return;
        s_started = true;
        ApplyChildDirectedSettings();
        CrossMauiMTAdmob.Current.Init(
            license: License,
            tagForUnderAgeOfConsent: true,
            initialiseConsentAtStartup: ConsentAvailable,
            debugMode: DebugMode,
            handleTrackingAuthorization: false); // no tracking (ATT) in an app that children use
#endif
    }

    /// <summary>
    /// Licencia de Plugin.MauiMTAdmob (opcional, -p:AdMobLicense). El formulario de consentimiento UMP
    /// del plugin solo funciona con licencia; sin ella las solicitudes salen igual marcadas como
    /// infantiles y para menores de la edad de consentimiento (anuncios no personalizados).
    /// </summary>
    public static string? License => BuildConfig.AdMobLicense.Length > 0 ? BuildConfig.AdMobLicense : null;

    public static bool ConsentAvailable => License is not null;

#if DEBUG
    public const bool DebugMode = true;
#else
    public const bool DebugMode = false;
#endif

    private static void ApplyChildDirectedSettings()
    {
        var ads = CrossMauiMTAdmob.Current;
        ads.TagForChildDirectedTreatment = MTTagForChildDirectedTreatment.TagForChildDirectedTreatmentTrue;
        ads.TagForUnderAgeOfConsent = MTTagForUnderAgeOfConsent.TagForUnderAgeOfConsentTrue;
        ads.MaxAdContentRating = MTMaxAdContentRating.MaxAdContentRatingG;
        ads.ComplyWithFamilyPolicies = true;
        ads.UserPersonalizedAds = false;
        // Sin licencia el plugin no puede pedir consentimiento: no se espera uno que nunca llegará.
        ads.SkipConsent = !ConsentAvailable;
    }
}

/// <summary>
/// AdMob con Plugin.MauiMTAdmob: recompensado con verificación del lado del servidor (SSV, userId =
/// id del perfil), intersticial cada N partidas (la cuenta la lleva <see cref="AdServiceBase"/>) y
/// banner en Home (<see cref="AdBanner"/>). Las unidades vienen de BuildConfig (propiedades MSBuild).
/// </summary>
public sealed class AdMobAdService() : AdServiceBase(InterstitialPolicy.Default)
{
    private const string RewardedQueue = "braintrain.rewarded";
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MaxAdDuration = TimeSpan.FromMinutes(5);

    public override bool BannerEnabled => BuildConfig.AdMobBannerId.Length > 0;
    public override bool RewardedEnabled => BuildConfig.AdMobRewardedId.Length > 0;
    protected override bool InterstitialEnabled => BuildConfig.AdMobInterstitialId.Length > 0;

    protected override async Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct)
    {
        var ads = CrossMauiMTAdmob.Current;
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<RewardedAdResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var earned = 0;

        void OnLoaded(object? sender, EventArgs e) => loaded.TrySetResult(true);
        void OnFailedToLoad(object? sender, MTEventArgs e) => loaded.TrySetResult(false);
        void OnEarned(object? sender, MTEventArgs e) => Interlocked.Exchange(ref earned, 1);
        void OnFailedToShow(object? sender, MTEventArgs e) => finished.TrySetResult(RewardedAdResult.Unavailable);
        void OnClosed(object? sender, EventArgs e)
        {
            if (Volatile.Read(ref earned) == 1)
            {
                finished.TrySetResult(RewardedAdResult.Earned);
                return;
            }
            // El aviso de recompensa puede llegar un instante después del cierre.
            _ = Task.Delay(300).ContinueWith(_ => finished.TrySetResult(
                Volatile.Read(ref earned) == 1 ? RewardedAdResult.Earned : RewardedAdResult.Dismissed),
                TaskScheduler.Default);
        }

        ads.OnRewardedLoaded += OnLoaded;
        ads.OnRewardedFailedToLoad += OnFailedToLoad;
        ads.OnUserEarnedReward += OnEarned;
        ads.OnRewardedFailedToShow += OnFailedToShow;
        ads.OnRewardedClosed += OnClosed;
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                // Se descarta cualquier anuncio en caché: cada recompensado lleva el userId SSV del
                // perfil actual (si cambió la cuenta, la vida iría a otro usuario).
                ads.EmptyRewardedAdsList(RewardedQueue);
                ads.LoadRewarded(BuildConfig.AdMobRewardedId,
                    new MTRewardedAdOptions { UserId = ssvUserId }, RewardedQueue);
            });

            if (!await loaded.Task.WaitAsync(LoadTimeout, ct))
                return RewardedAdResult.Unavailable;

            await MainThread.InvokeOnMainThreadAsync(() => ads.ShowRewarded(RewardedQueue));
            return await finished.Task.WaitAsync(MaxAdDuration, ct);
        }
        catch (TimeoutException)
        {
            return Volatile.Read(ref earned) == 1 ? RewardedAdResult.Earned : RewardedAdResult.Unavailable;
        }
        finally
        {
            ads.OnRewardedLoaded -= OnLoaded;
            ads.OnRewardedFailedToLoad -= OnFailedToLoad;
            ads.OnUserEarnedReward -= OnEarned;
            ads.OnRewardedFailedToShow -= OnFailedToShow;
            ads.OnRewardedClosed -= OnClosed;
        }
    }

    protected override void PrepareInterstitial()
    {
        var ads = CrossMauiMTAdmob.Current;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!ads.IsInterstitialLoaded())
                ads.LoadInterstitial(BuildConfig.AdMobInterstitialId);
        });
    }

    protected override async Task<bool> PresentInterstitialAsync(CancellationToken ct)
    {
        var ads = CrossMauiMTAdmob.Current;
        if (!await MainThread.InvokeOnMainThreadAsync(ads.IsInterstitialLoaded))
            return false;

        var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnClosed(object? sender, EventArgs e) => closed.TrySetResult(true);
        void OnFailedToShow(object? sender, MTEventArgs e) => closed.TrySetResult(false);

        ads.OnInterstitialClosed += OnClosed;
        ads.OnInterstitialFailedToShow += OnFailedToShow;
        try
        {
            await MainThread.InvokeOnMainThreadAsync(ads.ShowInterstitial);
            return await closed.Task.WaitAsync(MaxAdDuration, ct);
        }
        catch (TimeoutException)
        {
            return true; // se mostró pero no avisó el cierre: no se bloquea la navegación
        }
        finally
        {
            ads.OnInterstitialClosed -= OnClosed;
            ads.OnInterstitialFailedToShow -= OnFailedToShow;
        }
    }
}
#endif
