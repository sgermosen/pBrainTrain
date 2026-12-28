using System.Text;
using System.Text.Json;

namespace BrainTrain.App.Core.Host;

/// <summary>
/// The progress of the player on disk. A save is written whole to a file of its own, forced to the disk and only then
/// renamed over the current one, which stays as the previous copy. Whatever moment the phone dies at, a whole copy is left.
/// </summary>
/// <remarks>
/// The folder, the names and what is written in them can never change: an update finds there what the version before it
/// left, and the backup of the phone brings back that folder and nothing else (Platforms/Android/Resources/xml).
/// </remarks>
public sealed class ProgressFiles(string folder)
{
    /// <summary>Where they are, inside the private folder of the app.</summary>
    public const string Folder = "progress";

    private readonly string _fresh = Path.Combine(folder, "progress.new.json");
    private readonly string _current = Path.Combine(folder, "progress.json");
    private readonly string _previous = Path.Combine(folder, "progress.old.json");

    /// <summary>
    /// The newest copy that can be read. The fresh file only exists when something cut the save that was writing it:
    /// if it is whole, nothing is newer.
    /// </summary>
    public string? Read() => Whole(_fresh) ?? Whole(_current) ?? Whole(_previous);

    public void Write(string progress)
    {
        Directory.CreateDirectory(folder);
        using (var file = new FileStream(_fresh, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(Encoding.UTF8.GetBytes(progress));
            file.Flush(flushToDisk: true);
        }
        // A broken current file must not push out the last good one.
        if (Whole(_current) is not null)
            File.Move(_current, _previous, overwrite: true);
        File.Move(_fresh, _current, overwrite: true);
    }

    /// <summary>
    /// How many times the page had saved when it wrote this copy (its field <c>saves</c>), -1 if it does not say.
    /// null for what is not a progress: a file cut in half is never whole JSON, because the last brace is missing.
    /// </summary>
    public static long? SavesIn(string progress)
    {
        try
        {
            using var document = JsonDocument.Parse(progress);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            return root.TryGetProperty("saves", out var saves) && saves.ValueKind == JsonValueKind.Number
                   && saves.TryGetInt64(out var count) ? count : -1;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static string? Whole(string file)
    {
        try
        {
            var text = File.ReadAllText(file);
            return SavesIn(text) is null ? null : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
