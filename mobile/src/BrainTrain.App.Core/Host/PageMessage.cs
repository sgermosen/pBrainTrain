using System.Text.Json;

namespace BrainTrain.App.Core.Host;

/// <summary>How the phone answers a touch: a tap on anything, a right answer, a wrong one.</summary>
public enum Buzz { Light, Success, Error }

/// <summary>What the page of the game asks the app for. The contract is at the top of game/js/host.js.</summary>
public abstract record PageMessage
{
    /// <summary>An Android intent fails with about half a million characters; what the game shares takes a few hundred.</summary>
    public const int LongestShare = 10_000;

    /// <summary>The page is listening and wants its progress.</summary>
    public sealed record Hello : PageMessage;

    /// <summary>Its first screen can be seen.</summary>
    public sealed record Drawn : PageMessage;

    public sealed record Save(string Data) : PageMessage;
    public sealed record Haptic(Buzz Kind) : PageMessage;
    public sealed record Share(string Text) : PageMessage;
    public sealed record Open(string What) : PageMessage;

    /// <summary>The player pressed back where there is nothing left to go back to.</summary>
    public sealed record Exit : PageMessage;

    /// <returns>null for whatever is not exactly one of the messages above: the page may be newer than the app, or broken.</returns>
    public static PageMessage? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            return Field(root, "t") switch
            {
                "hello" => new Hello(),
                "drawn" => new Drawn(),
                "exit" => new Exit(),
                "save" when Field(root, "data") is { Length: > 0 } data => new Save(data),
                "share" when Field(root, "text") is { Length: > 0 and <= LongestShare } text => new Share(text),
                "open" when Field(root, "what") is { Length: > 0 } what => new Open(what),
                "haptic" => Field(root, "kind") switch
                {
                    "light" => new Haptic(Buzz.Light),
                    "success" => new Haptic(Buzz.Success),
                    "error" => new Haptic(Buzz.Error),
                    _ => null,
                },
                _ => null,
            };
        }
        // The last two are for text that is not valid UTF-16, as it comes and inside an escape.
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Field(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
