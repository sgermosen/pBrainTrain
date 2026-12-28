using BrainTrain.App.Core;

namespace BrainTrain.App.Services;

public sealed class MauiPreferences : IAppPreferences
{
    public string? Get(string key) => Preferences.Get(key, null);

    public void Set(string key, string? value)
    {
        if (value is null) Preferences.Remove(key);
        else Preferences.Set(key, value);
    }
}
