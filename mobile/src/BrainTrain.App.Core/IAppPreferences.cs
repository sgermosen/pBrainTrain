namespace BrainTrain.App.Core;

/// <summary>Small things that outlive the app and are not progress: the preferences of the phone.</summary>
public interface IAppPreferences
{
    string? Get(string key);
    void Set(string key, string? value);
}
