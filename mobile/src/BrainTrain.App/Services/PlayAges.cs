using Android.Gms.Extensions;
using BrainTrain.App.Core;
using Google.Android.Play.AgeSignals;
using Google.Android.Play.AgeSignals.Model;

namespace BrainTrain.App.Services;

/// <summary>
/// Play Age Signals. It answers only to an app that Google Play updates: to one that was installed by hand it says that
/// it is not its own, and the game goes by what the player says.
/// </summary>
public sealed class PlayAges : IStoreAges
{
    private IAgeSignalsManager? _play;

    private IAgeSignalsManager Play => _play ??= AgeSignalsManagerFactory.Create(Platform.AppContext);

    public async Task<bool> MustTellAsync(CancellationToken ct = default)
    {
        var here = await Play.GetApplicableAgeFeatures(ApplicableAgeFeaturesRequest.InvokeBuilder().Build()).AsAsync<ApplicableAgeFeaturesResult>();
        return here.Features().Any(feature => feature.IntValue() == ApplicableAgeFeature.MandatorySharing);
    }

    public async Task<int?> GetAtLeastAsync(CancellationToken ct = default)
    {
        if (Platform.CurrentActivity is not { } activity)
            return null;
        var access = await Play.RequestAgeSignalsAccess(AgeSignalsAccessRequest.InvokeBuilder().SetActivity(activity).Build()).AsAsync<AgeSignalsAccessResult>();
        if (access.AgeSignalsStatus()?.IntValue() != AgeSignalsStatus.Shared)
            return null;
        var age = await Play.CheckAgeSignals(AgeSignalsRequest.InvokeBuilder().Build()).AsAsync<AgeSignalsResult>();
        return age.AgeLower()?.IntValue();
    }
}
