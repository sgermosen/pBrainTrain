using System.Text.RegularExpressions;

namespace BrainTrain.App.Core.Host;

/// <summary>The Chromium that draws the page: on Android it is an app of its own (Android System WebView), as old as the phone left it.</summary>
public static partial class WebEngine
{
    /// <summary>
    /// The oldest one that can run the game. The canvas uses roundRect (99) and the engine structuredClone (98) and
    /// findLast (97). Whatever is newer than this in the CSS only costs a detail: text-wrap (114), :has (105), an
    /// unprefixed mask-image (120), paint-order on text (123).
    /// </summary>
    public const int Oldest = 99;

    /// <summary>The major version in a user agent, null if it does not say.</summary>
    public static int? VersionOf(string? userAgent) =>
        userAgent is not null && Chrome().Match(userAgent) is { Success: true } match
        && int.TryParse(match.Groups[1].ValueSpan, out var version) ? version : null;

    /// <summary>One that does not say its version gets the chance.</summary>
    public static bool CanPlay(string? userAgent) => VersionOf(userAgent) is not { } version || version >= Oldest;

    [GeneratedRegex(@"\bChrome/(\d{1,5})\.")]
    private static partial Regex Chrome();
}
