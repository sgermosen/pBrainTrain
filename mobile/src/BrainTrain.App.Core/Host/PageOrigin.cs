namespace BrainTrain.App.Core.Host;

/// <summary>
/// Where the page of the game lives: a made-up address that the web view answers from the files of the app. MAUI chooses
/// it, and it can never change: the web view keeps under it a copy of the progress, and by it the page knows that it is
/// inside the app and has to ask for the good one (game/js/host.js).
/// </summary>
public static class PageOrigin
{
    /// <summary>
    /// Whether the page may load this address. Only the files of the app and what the page makes itself (drawings in
    /// data: and blob:); anything else would leave the phone.
    /// </summary>
    public static bool Allows(string? address) => address is not null
        && (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || CanGoTo(address));

    /// <summary>Whether the web view may go there. A page of its own making would lose the game that is open.</summary>
    public static bool CanGoTo(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "app" && uri.Host == "0.0.0.1" && uri.IsDefaultPort && uri.UserInfo.Length == 0;
}
