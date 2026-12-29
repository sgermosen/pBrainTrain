using System.Text.Json;

namespace BrainTrain.App.Core.Host;

/// <summary>How the phone answers a touch: a tap on anything, a right answer, a wrong one.</summary>
public enum Buzz { Light, Success, Error }

/// <summary>What the page of the game asks the app for. The contract is at the top of game/js/host.js.</summary>
public abstract record PageMessage
{
    /// <summary>An Android intent fails with about half a million characters; what the game shares takes a few hundred.</summary>
    public const int LongestShare = 10_000;

    /// <summary>The game sells three things with short names: a page that asks for more than this is broken.</summary>
    public const int LongestProduct = 100;
    public const int MostProducts = 20;

    /// <summary>The longest thing that identifies a purchase is a purchase token of Google, of a few hundred characters.</summary>
    public const int LongestReceipt = 4_000;

    /// <summary>The page is listening and wants its progress.</summary>
    public sealed record Hello : PageMessage;

    /// <summary>Its first screen can be seen.</summary>
    public sealed record Drawn : PageMessage;

    public sealed record Save(string Data) : PageMessage;
    public sealed record Haptic(Buzz Kind) : PageMessage;
    public sealed record Share(string Text) : PageMessage;
    public sealed record Open(string What) : PageMessage;

    /// <summary>The player wants a copy of their progress in a file.</summary>
    public sealed record Keep(string Data) : PageMessage;

    /// <summary>The player wants to bring one.</summary>
    public sealed record Pick : PageMessage;

    /// <summary>The player pressed back where there is nothing left to go back to.</summary>
    public sealed record Exit : PageMessage;

    /// <summary>What is about money. An app built without it (GameMoney) does not hear it.</summary>
    public abstract record Money : PageMessage;

    /// <summary>What can this app sell and show? It never comes for a child.</summary>
    /// <param name="Once">Bought one time and owned for good.</param>
    /// <param name="Many">Used up, and can be bought again.</param>
    public sealed record Stock(IReadOnlyList<string> Once, IReadOnlyList<string> Many) : Money;

    /// <summary>The player has said how old they are: never a child here.</summary>
    public sealed record Age(AdAudience Audience) : Money;

    /// <summary>Show one rewarded video now.</summary>
    public sealed record Video : Money;

    /// <summary>The player does not wait for that video any more: it must not open over whatever they do now.</summary>
    public sealed record Drop : Money;

    public sealed record Buy(string Product) : Money;

    /// <summary>The player wants back what they bought before.</summary>
    public sealed record Restore : Money;

    /// <summary>What was bought is in the progress of the last <see cref="Save"/>, and its receipt too: the store can close it.</summary>
    public sealed record Granted(string Receipt) : Money;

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
                "keep" when Field(root, "data") is { Length: > 0 } copy => new Keep(copy),
                "pick" => new Pick(),
                "haptic" => Field(root, "kind") switch
                {
                    "light" => new Haptic(Buzz.Light),
                    "success" => new Haptic(Buzz.Success),
                    "error" => new Haptic(Buzz.Error),
                    _ => null,
                },
                "stock" when Products(root, "once") is { } once && Products(root, "many") is { } many
                             && once.Count + many.Count <= MostProducts => new Stock(once, many),
                "age" => Field(root, "band") switch
                {
                    "teen" => new Age(AdAudience.Teen),
                    "adult" => new Age(AdAudience.Adult),
                    _ => null,
                },
                "video" => new Video(),
                "drop" => new Drop(),
                "buy" when Field(root, "product") is { } product && IsProduct(product) => new Buy(product),
                "restore" => new Restore(),
                "granted" when Field(root, "receipt") is { Length: > 0 and <= LongestReceipt } receipt => new Granted(receipt),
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

    /// <returns>null if a single one of them is not a product id.</returns>
    private static List<string>? Products(JsonElement message, string name)
    {
        if (!message.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > MostProducts)
            return null;
        var ids = list.EnumerateArray().Select(id => id.ValueKind == JsonValueKind.String ? id.GetString()! : "").ToList();
        return ids.TrueForAll(IsProduct) ? ids : null;
    }

    private static bool IsProduct(string id) =>
        id.Length is > 0 and <= LongestProduct && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.');
}
