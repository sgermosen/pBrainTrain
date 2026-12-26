using BrainTrain.App.Core;
using BrainTrain.App.Host;
#if ADMOB
using Plugin.MauiMtAdmob;
using Plugin.MauiMtAdmob.Controls;
using Plugin.MauiMtAdmob.Extra;
#if ANDROID
using Android.Gms.Ads;
#else
using MT.GMA.iOS;
#endif
#endif

namespace BrainTrain.App.Services;

/// <summary>Banner de AdMob para el pie de Home.</summary>
public static class AdBanner
{
    /// <summary>Banner adaptativo anclado; null si la app se compiló sin AdMob o sin unidad banner.</summary>
    public static View? Create()
    {
#if ADMOB
        if (BuildConfig.AdMobBannerId.Length == 0)
            return null;
        AdMobSetup.Start(AdAudience.Child);
        return new MTAdView { AdsId = BuildConfig.AdMobBannerId, AdSize = BannerSize.AnchoredAdaptive };
#else
        return null;
#endif
    }
}

#if ADMOB
/// <summary>
/// AdMob for an app that children use. The SDK has one configuration for the whole app, and the plugin writes it again
/// with what is set here at every request. So who asks for an ad says who will see it right before, in the same turn of
/// the UI thread: the old pages, always a child; the game, whoever the player said that they are.
/// </summary>
public static class AdMobSetup
{
#if ANDROID
    private static WeakReference<MauiAppCompatActivity>? s_startedOn;
#else
    private static bool s_started;
#endif

    /// <summary>
    /// Says who will see the ads that are asked for from now on, and starts the SDK the first time: before the first old
    /// page opens, or when somebody of 13 or more plays a game that has videos (GameMoney). Never with the app, because
    /// it talks to Google's servers. On Android it holds on to the activity, so a new activity needs it again.
    /// </summary>
    public static void Start(AdAudience audience)
    {
        Address(audience);
        // It is for the consent form, that who is under age must not see. The requests say it by themselves.
        var underAge = AdTreatment.For(audience).UnderAgeOfConsent;
#if ANDROID
        if (Platform.CurrentActivity is not MauiAppCompatActivity activity || (s_startedOn?.TryGetTarget(out var last) == true && last == activity))
            return;
        s_startedOn = new(activity);
        CrossMauiMTAdmob.Current.Init(activity, BuildConfig.AdMobAppId,
            license: License,
            tagForUnderAgeOfConsent: underAge,
            initialiseConsentAtStartup: ConsentAvailable,
            debugMode: DebugMode);
#else
        if (s_started)
            return;
        s_started = true;
        CrossMauiMTAdmob.Current.Init(
            license: License,
            tagForUnderAgeOfConsent: underAge,
            initialiseConsentAtStartup: ConsentAvailable,
            debugMode: DebugMode,
            handleTrackingAuthorization: false); // no tracking (ATT) in an app that children use
#endif
    }

    /// <summary>
    /// Licence of Plugin.MauiMTAdmob (optional, -p:AdMobLicense). The consent form of the plugin (UMP) only works with
    /// one; without it the requests go out all the same, never personalised and saying who will see the ad.
    /// </summary>
    public static string? License => BuildConfig.AdMobLicense.Length > 0 ? BuildConfig.AdMobLicense : null;

    public static bool ConsentAvailable => License is not null;

#if DEBUG
    public const bool DebugMode = true;
#else
    public const bool DebugMode = false;
#endif

    private static void Address(AdAudience audience)
    {
        var (childDirected, underAgeOfConsent) = AdTreatment.For(audience);
        var ads = CrossMauiMTAdmob.Current;
        ads.TagForChildDirectedTreatment = childDirected
            ? MTTagForChildDirectedTreatment.TagForChildDirectedTreatmentTrue
            : MTTagForChildDirectedTreatment.TagForChildDirectedTreatmentFalse;
        ads.TagForUnderAgeOfConsent = underAgeOfConsent
            ? MTTagForUnderAgeOfConsent.TagForUnderAgeOfConsentTrue
            : MTTagForUnderAgeOfConsent.TagForUnderAgeOfConsentFalse;
        ads.MaxAdContentRating = MTMaxAdContentRating.MaxAdContentRatingG;
        ads.ComplyWithFamilyPolicies = true;
        ads.UserPersonalizedAds = false;
        // Sin licencia el plugin no puede pedir consentimiento: no se espera uno que nunca llegará.
        ads.SkipConsent = !ConsentAvailable;

        // The plugin only tells the SDK at the first request, and by then it has started and may have asked for ads by itself.
#if ANDROID
        MobileAds.RequestConfiguration = new RequestConfiguration.Builder()
            .SetTagForChildDirectedTreatment((int)ads.TagForChildDirectedTreatment)
            .SetTagForUnderAgeOfConsent((int)ads.TagForUnderAgeOfConsent)
            .SetMaxAdContentRating(RequestConfiguration.MaxAdContentRatingG)
            .Build();
#else
        var sdk = GADMobileAds.SharedInstance.RequestConfiguration;
        sdk.TagForChildDirectedTreatment = childDirected;
        sdk.TagForUnderAgeOfConsent = underAgeOfConsent;
        sdk.MaxAdContentRating = "G";
#endif
    }
}

/// <summary>
/// AdMob through Plugin.MauiMTAdmob. For the old pages: a rewarded video with server-side verification (SSV, userId = id
/// of the profile), an interstitial every so many games (<see cref="AdServiceBase"/> counts them) and a banner in Home
/// (<see cref="AdBanner"/>). For the game, only rewarded videos, that nobody verifies. The units come from BuildConfig.
/// </summary>
public sealed class AdMobAdService() : AdServiceBase(InterstitialPolicy.Default)
{
    private const string RewardedQueue = "braintrain.rewarded";
    private const string TeenQueue = "braintrain.game.teen";
    private const string AdultQueue = "braintrain.game.adult";
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MaxAdDuration = TimeSpan.FromMinutes(5);

    /// <summary>Google takes back a video that waits for an hour.</summary>
    private static readonly TimeSpan VideoLife = TimeSpan.FromMinutes(55);

    /// <summary>Who leaves the app halfway and comes back is paid; one that has not ended after this must not hold back the next.</summary>
    private static readonly TimeSpan LongestVideo = TimeSpan.FromHours(1);

    /// <summary>One load at a time: what the plugin says about them does not tell which one it was.</summary>
    private readonly SemaphoreSlim _loads = new(1, 1);
    private DateTime _videoAskedAt;

    public override bool BannerEnabled => BuildConfig.AdMobBannerId.Length > 0;
    public override bool RewardedEnabled => BuildConfig.AdMobRewardedId.Length > 0;
    protected override bool InterstitialEnabled => BuildConfig.AdMobInterstitialId.Length > 0;

    protected override async Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct)
    {
        await _loads.WaitAsync(ct);
        try
        {
            // Never one that was waiting: each one carries the userId of the profile that asks for it (after changing the
            // account, the life would go to somebody else).
            if (!await LoadAsync(AdAudience.Child, RewardedQueue, new MTRewardedAdOptions { UserId = ssvUserId }, ct))
                return RewardedAdResult.Unavailable;
        }
        finally
        {
            _loads.Release();
        }
        return await ShowAsync(RewardedQueue, MaxAdDuration, () => { }, ct);
    }

    protected override async void LoadVideo(AdAudience audience)
    {
        try { await FindVideoAsync(audience); }
        catch (Exception e) { OnAdError(e); }
    }

    protected override async Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
    {
        // One that takes too long goes on loading, for the next time.
        if (!await FindVideoAsync(audience).WaitAsync(hurry) || hurry.IsCancellationRequested || !GameIsInFront)
            return RewardedAdResult.Unavailable;
        showing();
        return await ShowAsync(QueueOf(audience), LongestVideo, earned, CancellationToken.None);
    }

    private static string QueueOf(AdAudience audience) => audience == AdAudience.Adult ? AdultQueue : TeenQueue;

    /// <summary>Over the old pages nobody has said their age: no ad is asked for, nor shown, for whoever plays the game under them.</summary>
    private static bool GameIsInFront => Shell.Current?.CurrentPage is GamePage;

    /// <summary>Leaves a video of the game waiting in its queue, if there is not one already.</summary>
    private async Task<bool> FindVideoAsync(AdAudience audience)
    {
        var queue = QueueOf(audience);
        await _loads.WaitAsync();
        try
        {
            if (!GameIsInFront)
                return false;
            AdMobSetup.Start(audience);
            if (DateTime.UtcNow - _videoAskedAt < VideoLife && CrossMauiMTAdmob.Current.IsRewardedLoaded(queue))
                return true;
            _videoAskedAt = DateTime.UtcNow;
            return await LoadAsync(audience, queue, null, CancellationToken.None);
        }
        finally
        {
            _loads.Release();
        }
    }

    /// <summary>
    /// Asks for a video in place of any other that was waiting: without a licence the plugin keeps a single one for the
    /// whole app, and with one in its hands it ignores the next request without a word.
    /// </summary>
    private static async Task<bool> LoadAsync(AdAudience audience, string queue, MTRewardedAdOptions? options, CancellationToken ct)
    {
        var ads = CrossMauiMTAdmob.Current;
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnLoaded(object? sender, EventArgs e)
        {
            if (ads.IsRewardedLoaded(queue))
                loaded.TrySetResult(true);
        }
        void OnFailedToLoad(object? sender, MTEventArgs e) => loaded.TrySetResult(false);

        ads.OnRewardedLoaded += OnLoaded;
        ads.OnRewardedFailedToLoad += OnFailedToLoad;
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                AdMobSetup.Start(audience);
                foreach (var any in new[] { RewardedQueue, TeenQueue, AdultQueue })
                    ads.EmptyRewardedAdsList(any);
                ads.LoadRewarded(BuildConfig.AdMobRewardedId, options, queue);
            });
            return await loaded.Task.WaitAsync(LoadTimeout, ct);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            ads.OnRewardedLoaded -= OnLoaded;
            ads.OnRewardedFailedToLoad -= OnFailedToLoad;
        }
    }

    private static async Task<RewardedAdResult> ShowAsync(string queue, TimeSpan longest, Action earned, CancellationToken ct)
    {
        var ads = CrossMauiMTAdmob.Current;
        var finished = new TaskCompletionSource<RewardedAdResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var paid = 0;

        void OnEarned(object? sender, MTEventArgs e)
        {
            Interlocked.Exchange(ref paid, 1);
            earned();
        }
        void OnFailedToShow(object? sender, MTEventArgs e) => finished.TrySetResult(RewardedAdResult.Unavailable);
        void OnClosed(object? sender, EventArgs e)
        {
            if (Volatile.Read(ref paid) == 1)
            {
                finished.TrySetResult(RewardedAdResult.Earned);
                return;
            }
            // El aviso de recompensa puede llegar un instante después del cierre.
            _ = Task.Delay(300).ContinueWith(_ => finished.TrySetResult(
                Volatile.Read(ref paid) == 1 ? RewardedAdResult.Earned : RewardedAdResult.Dismissed),
                TaskScheduler.Default);
        }

        ads.OnUserEarnedReward += OnEarned;
        ads.OnRewardedFailedToShow += OnFailedToShow;
        ads.OnRewardedClosed += OnClosed;
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                var waiting = ads.GetNumberOfRewardedLoaded(queue);
                ads.ShowRewarded(queue);
                // With nothing to show, or nothing to show it over, the plugin does not say a word.
                if (ads.GetNumberOfRewardedLoaded(queue) >= waiting)
                    finished.TrySetResult(RewardedAdResult.Unavailable);
            });
            return await finished.Task.WaitAsync(longest, ct);
        }
        catch (TimeoutException)
        {
            return Volatile.Read(ref paid) == 1 ? RewardedAdResult.Earned : RewardedAdResult.Unavailable;
        }
        finally
        {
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
            AdMobSetup.Start(AdAudience.Child);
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
