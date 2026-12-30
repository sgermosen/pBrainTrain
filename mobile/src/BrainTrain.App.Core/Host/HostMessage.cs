using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace BrainTrain.App.Core.Host;

/// <summary>What the clock and the navigation bar cover of the page, in CSS pixels.</summary>
public readonly record struct Edges(double Top, double Bottom);

/// <summary>What the app lives on, have it something to show or to sell now or not.</summary>
public readonly record struct Funding(bool Ads, bool Shop);

/// <summary>What the app tells the page of the game. The contract is at the top of game/js/host.js.</summary>
public static class HostMessage
{
    public const string Back = """{"t":"back"}""";

    /// <summary>The answer to hello. With no progress it only says how the screen is now, and the page keeps its own.</summary>
    /// <param name="policy">The app can open its privacy policy.</param>
    /// <param name="contribute">The app can open the page that says how to help the game.</param>
    /// <param name="source">The app can open its source code.</param>
    public static string Host(
        string? save, Edges edges, string platform, string version, Funding funding, bool policy, bool contribute, bool source) => Write("host", json =>
    {
        json.WriteString("save", save);
        json.WriteNumber("top", Math.Round(edges.Top, 2));
        json.WriteNumber("bottom", Math.Round(edges.Bottom, 2));
        json.WriteString("platform", platform);
        json.WriteString("version", version);
        json.WriteBoolean("ads", funding.Ads);
        json.WriteBoolean("shop", funding.Shop);
        json.WriteBoolean("policy", policy);
        json.WriteBoolean("contribute", contribute);
        json.WriteBoolean("source", source);
    });

    public static string Sleep(bool on) => Write("sleep", json => json.WriteBoolean("on", on));

    /// <summary>What became of the copy that the player wanted.</summary>
    public static string Kept(CopyEnd end) => Write("kept", json => json.WriteString("why", end.ToString().ToLowerInvariant()));

    /// <summary>The file that the player chose.</summary>
    /// <param name="text">null if they chose none, empty if it could not be read.</param>
    public static string Picked(string? text) => Write("picked", json => json.WriteString("text", text));

    /// <summary>What this app can show and sell. An app with neither never says it.</summary>
    /// <param name="products">Each with the price as the store writes it.</param>
    public static string Booth(bool videos, IEnumerable<(string Id, string Price)> products) => Write("booth", json =>
    {
        json.WriteBoolean("videos", videos);
        json.WriteStartArray("products");
        foreach (var (id, price) in products)
        {
            json.WriteStartObject();
            json.WriteString("id", id);
            json.WriteString("price", price);
            json.WriteEndObject();
        }
        json.WriteEndArray();
    });

    /// <summary>The end of a video.</summary>
    /// <param name="why"><c>seen</c>: the reward was earned; <c>closed</c>: left before; <c>none</c>: there was nothing to show.</param>
    public static string Video(string why) => Write("video", json =>
    {
        json.WriteBoolean("seen", why == "seen");
        json.WriteString("why", why);
    });

    /// <summary>A purchase that is charged. The page answers <c>granted</c> with the same receipt once it has given it.</summary>
    public static string Bought(string product, string receipt) => Write("bought", json =>
    {
        json.WriteString("product", product);
        json.WriteString("receipt", receipt);
    });

    /// <summary>The end of a buy.</summary>
    /// <param name="why"><c>done</c>, <c>cancelled</c>, <c>pending</c> (the payment is not confirmed yet) or <c>failed</c>.</param>
    public static string Sold(string product, string why) => Write("sold", json =>
    {
        json.WriteString("product", product);
        json.WriteString("why", why);
    });

    /// <summary>The end of a restore.</summary>
    /// <param name="found">How many purchases were found, null if the store did not answer.</param>
    public static string Restored(int? found) => Write("restored", json =>
    {
        if (found is { } count)
            json.WriteNumber("found", count);
        else
            json.WriteNull("found");
    });

    // It never goes inside HTML, so only what JSON itself demands is escaped: a progress full of quotes would double.
    private static readonly JsonWriterOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Write(string type, Action<Utf8JsonWriter> rest)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Plain))
        {
            json.WriteStartObject();
            json.WriteString("t", type);
            rest(json);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
