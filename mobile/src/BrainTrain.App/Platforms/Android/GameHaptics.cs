using Android.Content;
using Android.Media;
using Android.OS;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Host;

/// <summary>A tick, two rising knocks or two hard ones: a player who is not looking can tell a right answer from a wrong one.</summary>
internal static class GameHaptics
{
    private static readonly long[] Tick = [0, 10];
    private static readonly long[] Success = [0, 14, 40, 22];
    private static readonly long[] Error = [0, 34, 50, 34];

    /// <summary>Never throws: a phone without a motor, or that forbids it, simply does not vibrate.</summary>
    public static void Play(Buzz kind)
    {
        try
        {
            if (Motor() is { HasVibrator: true } motor)
                Play(motor, kind);
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[Game] Could not vibrate: {e.Message}");
        }
    }

    private static Vibrator? Motor() => OperatingSystem.IsAndroidVersionAtLeast(31)
        ? (Platform.AppContext.GetSystemService(Context.VibratorManagerService) as VibratorManager)?.DefaultVibrator
        : Platform.AppContext.GetSystemService(Context.VibratorService) as Vibrator;

    private static void Play(Vibrator motor, Buzz kind)
    {
        var pattern = kind switch { Buzz.Success => Success, Buzz.Error => Error, _ => Tick };
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            motor.Vibrate(pattern, -1);
            return;
        }

        var effect = kind == Buzz.Light && OperatingSystem.IsAndroidVersionAtLeast(29)
            ? VibrationEffect.CreatePredefined(VibrationEffect.EffectTick)
            : VibrationEffect.CreateWaveform(pattern, -1);
        // As an answer to a touch, so that the switch for that in the settings of the phone turns it off.
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            motor.Vibrate(effect!, VibrationAttributes.CreateForUsage((int)VibrationAttributesUsageType.Touch));
        else
            motor.Vibrate(effect, new AudioAttributes.Builder().SetUsage(AudioUsageKind.AssistanceSonification)!.Build());
    }
}
