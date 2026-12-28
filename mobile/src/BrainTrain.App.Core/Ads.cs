namespace BrainTrain.App.Core;

/// <summary>How a rewarded video ended.</summary>
public enum RewardedAdResult
{
    /// <summary>Watched to its end: it pays.</summary>
    Earned,
    /// <summary>Closed before.</summary>
    Dismissed,
    /// <summary>There was none: no network, nothing to show, no consent, or an app without ads.</summary>
    Unavailable
}

/// <summary>Who will see an ad, as the player said it. A child never gets this far: the page does not speak of money with one.</summary>
public enum AdAudience
{
    /// <summary>13 to 17.</summary>
    Teen,
    /// <summary>18 or more.</summary>
    Adult
}

/// <summary>The ads of the game: only videos that the player asks for, and that give something for watching them.</summary>
public interface IAdService
{
    /// <summary>The app was built with something to show.</summary>
    bool RewardedEnabled { get; }

    /// <summary>
    /// Loads a video ahead, if there is none waiting. Returns at once and never throws. The first call is what starts
    /// the ads SDK, so it must not come before the player has said their age.
    /// </summary>
    void PrepareVideo(AdAudience audience);

    /// <summary>Shows a video, loading it first if none was waiting. Never throws. One at a time.</summary>
    /// <param name="showing">The video covers the screen from now on. Called on the UI thread.</param>
    /// <param name="earned">It has been watched, and it may still be on the screen: the app can die before it closes. On any thread.</param>
    /// <param name="hurry">The player does not wait any longer. It only counts until <paramref name="showing"/>: a video that comes late is not shown, and waits for the next time.</param>
    Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry);
}

/// <summary>What every ads service promises to the game, whatever its SDK does: one video at a time, and no failure that gets out.</summary>
public abstract class AdServiceBase : IAdService
{
    private int _videoOn;

    public abstract bool RewardedEnabled { get; }

    public void PrepareVideo(AdAudience audience)
    {
        if (!RewardedEnabled)
            return;
        try { LoadVideo(audience); }
        catch (Exception e) { OnAdError(e); }
    }

    public async Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry)
    {
        if (!RewardedEnabled || Interlocked.Exchange(ref _videoOn, 1) == 1)
            return RewardedAdResult.Unavailable;
        try
        {
            return await PresentVideoAsync(audience, showing, earned, hurry);
        }
        catch (Exception e)
        {
            if (!hurry.IsCancellationRequested)
                OnAdError(e);
            return RewardedAdResult.Unavailable;
        }
        finally
        {
            Volatile.Write(ref _videoOn, 0);
        }
    }

    /// <summary>Starts to load a video, without waiting for it.</summary>
    protected abstract void LoadVideo(AdAudience audience);

    /// <summary>Shows a video. See <see cref="ShowVideoAsync"/>, which is the only one that calls it.</summary>
    protected abstract Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry);

    protected virtual void OnAdError(Exception error) =>
        System.Diagnostics.Debug.WriteLine($"[Ads] {error.GetType().Name}: {error.Message}");
}

/// <summary>No ads: a shop without the IDs of AdMob, or a platform where its SDK does not exist (Mac Catalyst).</summary>
public sealed class NoAdsService : IAdService
{
    public bool RewardedEnabled => false;
    public void PrepareVideo(AdAudience audience) { }
    public Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry) =>
        Task.FromResult(RewardedAdResult.Unavailable);
}
