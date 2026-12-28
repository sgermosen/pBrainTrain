using BrainTrain.App.Core;
using Plugin.MauiMtAdmob;
using Plugin.MauiMtAdmob.Extra;
#if ANDROID
using Android.Gms.Ads;
#else
using MT.GMA.iOS;
#endif

namespace BrainTrain.App.Services;

/// <summary>
/// AdMob for an app that children use too, although it never asks for an ad for one. The SDK has one configuration for
/// the whole app, and the plugin writes it again with what is set here at every request. So who asks for an ad says who
/// will see it right before, in the same turn of the UI thread.
/// </summary>
public static class AdMobSetup
{
#if ANDROID
    private static WeakReference<MauiAppCompatActivity>? s_startedOn;
#else
    private static bool s_started;
#endif

    /// <summary>
    /// Says who will see the ads that are asked for from now on, and starts the SDK the first time: when somebody of 13
    /// or more plays a game that has videos (GameMoney). Never with the app, because it talks to Google's servers. On
    /// Android it holds on to the activity, so a new activity needs it again.
    /// </summary>
    public static void Start(AdAudience audience)
    {
        var underAge = audience != AdAudience.Adult;
        Address(underAge);
        // Here it is for the consent form, that who is under age must not see. The requests say it by themselves.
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
    private static string? License => BuildConfig.AdMobLicense.Length > 0 ? BuildConfig.AdMobLicense : null;

    private static bool ConsentAvailable => License is not null;

#if DEBUG
    private const bool DebugMode = true;
#else
    private const bool DebugMode = false;
#endif

    private static void Address(bool underAgeOfConsent)
    {
        var ads = CrossMauiMTAdmob.Current;
        ads.TagForChildDirectedTreatment = MTTagForChildDirectedTreatment.TagForChildDirectedTreatmentFalse;
        ads.TagForUnderAgeOfConsent = underAgeOfConsent
            ? MTTagForUnderAgeOfConsent.TagForUnderAgeOfConsentTrue
            : MTTagForUnderAgeOfConsent.TagForUnderAgeOfConsentFalse;
        ads.MaxAdContentRating = MTMaxAdContentRating.MaxAdContentRatingG;
        ads.ComplyWithFamilyPolicies = true;
        ads.UserPersonalizedAds = false;
        ads.SkipConsent = !ConsentAvailable; // otherwise it would wait for one that never comes

        // The plugin only tells the SDK at the first request, and by then it has started and may have asked for ads by itself.
#if ANDROID
        MobileAds.RequestConfiguration = new RequestConfiguration.Builder()
            .SetTagForChildDirectedTreatment((int)ads.TagForChildDirectedTreatment)
            .SetTagForUnderAgeOfConsent((int)ads.TagForUnderAgeOfConsent)
            .SetMaxAdContentRating(RequestConfiguration.MaxAdContentRatingG)
            .Build();
#else
        var sdk = GADMobileAds.SharedInstance.RequestConfiguration;
        sdk.TagForChildDirectedTreatment = false;
        sdk.TagForUnderAgeOfConsent = underAgeOfConsent;
        sdk.MaxAdContentRating = "G";
#endif
    }
}

/// <summary>AdMob through Plugin.MauiMTAdmob: rewarded videos, that no server verifies. The unit comes from BuildConfig.</summary>
public sealed class AdMobAdService : AdServiceBase
{
    private const string TeenQueue = "game.teen";
    private const string AdultQueue = "game.adult";
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Google takes back a video that waits for an hour.</summary>
    private static readonly TimeSpan VideoLife = TimeSpan.FromMinutes(55);

    /// <summary>Who leaves the app halfway and comes back is paid; one that has not ended after this must not hold back the next.</summary>
    private static readonly TimeSpan LongestVideo = TimeSpan.FromHours(1);

    /// <summary>One load at a time: what the plugin says about them does not tell which one it was.</summary>
    private readonly SemaphoreSlim _loads = new(1, 1);
    private DateTime _videoAskedAt;

    public override bool RewardedEnabled => BuildConfig.AdMobRewardedId.Length > 0;

    protected override async void LoadVideo(AdAudience audience)
    {
        try { await FindVideoAsync(audience); }
        catch (Exception e) { OnAdError(e); }
    }

    protected override async Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
    {
        // One that takes too long goes on loading, for the next time.
        if (!await FindVideoAsync(audience).WaitAsync(hurry) || hurry.IsCancellationRequested)
            return RewardedAdResult.Unavailable;
        showing();
        return await ShowAsync(QueueOf(audience), earned);
    }

    private static string QueueOf(AdAudience audience) => audience == AdAudience.Adult ? AdultQueue : TeenQueue;

    /// <summary>Leaves a video waiting in its queue, if there is not one already.</summary>
    private async Task<bool> FindVideoAsync(AdAudience audience)
    {
        var queue = QueueOf(audience);
        await _loads.WaitAsync();
        try
        {
            AdMobSetup.Start(audience);
            if (DateTime.UtcNow - _videoAskedAt < VideoLife && CrossMauiMTAdmob.Current.IsRewardedLoaded(queue))
                return true;
            _videoAskedAt = DateTime.UtcNow;
            return await LoadAsync(audience, queue);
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
    private static async Task<bool> LoadAsync(AdAudience audience, string queue)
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
                ads.EmptyRewardedAdsList(TeenQueue);
                ads.EmptyRewardedAdsList(AdultQueue);
                ads.LoadRewarded(BuildConfig.AdMobRewardedId, null, queue);
            });
            return await loaded.Task.WaitAsync(LoadTimeout);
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

    private static async Task<RewardedAdResult> ShowAsync(string queue, Action earned)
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
            // The reward may be told an instant after the end.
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
            return await finished.Task.WaitAsync(LongestVideo);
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
}
