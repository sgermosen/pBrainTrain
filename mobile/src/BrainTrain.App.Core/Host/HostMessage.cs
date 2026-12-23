using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace BrainTrain.App.Core.Host;

/// <summary>What the clock and the navigation bar cover of the page, in CSS pixels.</summary>
public readonly record struct Edges(double Top, double Bottom);

/// <summary>What the app tells the page of the game. The contract is at the top of game/js/host.js.</summary>
public static class HostMessage
{
    public const string Back = """{"t":"back"}""";

    /// <summary>The answer to hello. With no progress it only says how the screen is now, and the page keeps its own.</summary>
    public static string Host(string? save, Edges edges, string platform, string version) => Write("host", json =>
    {
        json.WriteString("save", save);
        json.WriteNumber("top", Math.Round(edges.Top, 2));
        json.WriteNumber("bottom", Math.Round(edges.Bottom, 2));
        json.WriteString("platform", platform);
        json.WriteString("version", version);
    });

    public static string Sleep(bool on) => Write("sleep", json => json.WriteBoolean("on", on));

    /// <param name="hash">The tail of the link that opened the app, with its «#».</param>
    public static string Link(string hash) => Write("link", json => json.WriteString("hash", hash));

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
