using BrainTrain.App.Core;

namespace BrainTrain.App.Core.Tests;

/// <summary>What every ads service promises to the game, whatever the SDK of the platform does.</summary>
public class GameVideoTests
{
    private sealed class Ads(bool rewarded = true) : AdServiceBase
    {
        public List<string> Asked { get; } = [];
        public List<Exception> Errors { get; } = [];
        public Exception? Fails { get; set; }
        public TaskCompletionSource<RewardedAdResult> Screen { get; private set; } = new();
        public Action Earned { get; private set; } = () => { };

        public override bool BannerEnabled => false;
        public override bool RewardedEnabled => rewarded;
        protected override bool InterstitialEnabled => false;
        protected override Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct) => throw new NotImplementedException();
        protected override Task<bool> PresentInterstitialAsync(CancellationToken ct) => throw new NotImplementedException();
        protected override void OnAdError(Exception error) => Errors.Add(error);

        protected override void LoadVideo(AdAudience audience)
        {
            Asked.Add($"load {audience}");
            if (Fails is not null) throw Fails;
        }

        protected override Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
        {
            Asked.Add($"show {audience}");
            if (Fails is not null) throw Fails;
            (Screen, Earned) = (new(), earned);
            showing();
            return Screen.Task;
        }
    }

    [Fact]
    public async Task Each_video_is_asked_for_its_audience()
    {
        var ads = new Ads();
        var (shown, earned) = (0, 0);
        ads.PrepareVideo(AdAudience.Teen);
        var video = ads.ShowVideoAsync(AdAudience.Teen, () => shown++, () => earned++, default);
        Assert.Equal((1, 0), (shown, earned));
        ads.Earned();
        ads.Screen.SetResult(RewardedAdResult.Earned);
        Assert.Equal(RewardedAdResult.Earned, await video);
        Assert.Equal((1, 1), (shown, earned));
        Assert.Equal(["load Teen", "show Teen"], ads.Asked);
    }

    [Fact]
    public async Task There_is_never_one_video_over_another()
    {
        var ads = new Ads();
        var first = ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default);
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default));
        ads.Screen.SetResult(RewardedAdResult.Dismissed);
        Assert.Equal(RewardedAdResult.Dismissed, await first);

        var next = ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default);
        ads.Screen.SetResult(RewardedAdResult.Earned);
        Assert.Equal(RewardedAdResult.Earned, await next);
    }

    [Fact]
    public async Task An_SDK_that_falls_over_is_only_a_video_that_there_was_not()
    {
        var ads = new Ads { Fails = new InvalidOperationException("not initialised") };
        ads.PrepareVideo(AdAudience.Adult);
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default));
        Assert.Equal(2, ads.Errors.Count);

        ads.Fails = null; // and it does not leave the next one waiting behind it
        var next = ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default);
        ads.Screen.SetResult(RewardedAdResult.Earned);
        Assert.Equal(RewardedAdResult.Earned, await next);
    }

    [Fact]
    public async Task Giving_up_is_not_an_error()
    {
        var ads = new Ads { Fails = new OperationCanceledException() };
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, new CancellationToken(canceled: true)));
        Assert.Empty(ads.Errors);
    }

    [Fact]
    public async Task An_app_without_that_unit_does_not_touch_the_SDK()
    {
        var ads = new Ads(rewarded: false);
        ads.PrepareVideo(AdAudience.Adult);
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowVideoAsync(AdAudience.Adult, () => { }, () => { }, default));
        Assert.Empty(ads.Asked);

        var none = new NoAdsService();
        none.PrepareVideo(AdAudience.Adult);
        Assert.Equal(RewardedAdResult.Unavailable, await none.ShowVideoAsync(AdAudience.Adult, () => throw new InvalidOperationException(), () => { }, default));
    }

    [Fact]
    public void Each_request_says_who_will_see_it()
    {
        Assert.Equal(new AdTreatment(ChildDirected: true, UnderAgeOfConsent: true), AdTreatment.For(AdAudience.Child));
        Assert.Equal(new AdTreatment(ChildDirected: false, UnderAgeOfConsent: true), AdTreatment.For(AdAudience.Teen));
        Assert.Equal(new AdTreatment(ChildDirected: false, UnderAgeOfConsent: false), AdTreatment.For(AdAudience.Adult));
    }
}
