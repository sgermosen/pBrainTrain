using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Primitives;

namespace BrainTrain.Api.Services;

/// <summary>
/// Imágenes de preguntas subidas desde el admin: PNG, JPG o WebP de hasta 1 MB, reconocidas por
/// sus bytes mágicos (nunca por el nombre ni el Content-Type) y guardadas con un nombre aleatorio.
/// Se sirven en /img/q/{archivo}. Por defecto van a wwwroot/img/q, junto a las del seed;
/// Admin:ImagesPath permite otra carpeta (p. ej. una persistente fuera de la carpeta que se
/// reemplaza en cada despliegue), que Program sirve también en /img/q.
/// </summary>
public sealed partial class QuestionImageStore
{
    public const long MaxBytes = 1024 * 1024;
    public const string RequestPath = "/img/q";
    private const string StoredPrefix = "img/q/";

    private readonly string? _seedDirectory;

    public QuestionImageStore(string uploadDirectory, string? seedDirectory)
    {
        UploadDirectory = Path.GetFullPath(uploadDirectory);
        _seedDirectory = seedDirectory is null ? null : Path.GetFullPath(seedDirectory);
    }

    /// <summary>Carpeta donde se guardan las subidas.</summary>
    public string UploadDirectory { get; }

    /// <summary>true si las subidas van fuera de wwwroot/img/q y hay que servirlas aparte.</summary>
    public bool IsSeparateFromWebRoot =>
        _seedDirectory is null || !string.Equals(
            Path.TrimEndingDirectorySeparator(UploadDirectory), Path.TrimEndingDirectorySeparator(_seedDirectory),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Extensión según los bytes mágicos (png, jpg, webp) o null si no es una imagen admitida.</summary>
    public static string? DetectExtension(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (bytes.StartsWith(png)) return "png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "jpg";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    /// <summary>Guarda la imagen con un nombre aleatorio y devuelve su ruta pública ("/img/q/&lt;id&gt;.&lt;ext&gt;").</summary>
    public async Task<string> SaveAsync(byte[] content, string extension, CancellationToken ct)
    {
        Directory.CreateDirectory(UploadDirectory);
        var name = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + "." + extension;
        await using (var file = new FileStream(Path.Combine(UploadDirectory, name), FileMode.CreateNew, FileAccess.Write))
            await file.WriteAsync(content, ct);
        return RequestPath + "/" + name;
    }

    /// <summary>
    /// Ruta de imagen que manda el admin ("/img/q/x.png" o "img/q/x.png") → como se guarda en la
    /// pregunta: "img/q/x.png", relativa como las del seed (la app le antepone la URL de la API).
    /// Vacía → sin imagen. Error si no es una imagen existente de /img/q.
    /// </summary>
    public (string? Path, string? Error) NormalizeQuestionPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return (null, null);
        var relative = path.Trim().TrimStart('/');
        if (!relative.StartsWith(StoredPrefix, StringComparison.Ordinal)
            || !FileName().IsMatch(relative[StoredPrefix.Length..]))
            return (null, "La imagen debe ser una de /img/q subida desde el editor (png, jpg o webp).");

        var file = relative[StoredPrefix.Length..];
        var exists = File.Exists(Path.Combine(UploadDirectory, file))
                     || (_seedDirectory is not null && File.Exists(Path.Combine(_seedDirectory, file)));
        return exists ? (relative, null) : (null, "Esa imagen no existe en el servidor: vuelve a subirla.");
    }

    /// <summary>Sin barras ni "..": solo un nombre de archivo de /img/q.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,63}\.(png|jpg|jpeg|webp)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileName();
}

/// <summary>
/// Reglas de la clave del panel de administración (Admin:Key, header X-Admin-Key): al menos 32
/// caracteres y nunca el valor de ejemplo de la guía de publicación; si no, el panel queda
/// desactivado (503 admin_key_insecure) en vez de aceptar una clave adivinable.
/// </summary>
public static class AdminKeyPolicy
{
    public const int MinLength = 32;

    /// <summary>El valor de ejemplo de docs/PUBLICACION.md: nunca vale como clave real.</summary>
    public const string GuideExample = "una-clave-larga-y-aleatoria-de-32+caracteres";

    public static bool IsSecure(string key) =>
        key.Length >= MinLength && !string.Equals(key.Trim(), GuideExample, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compara en tiempo constante (no filtra cuántos caracteres coinciden).</summary>
    public static bool Matches(StringValues given, string key) =>
        given.Count == 1 && given[0] is { } value
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(key));
}
