using System.Security.Cryptography;
using System.Text;

namespace BrainTrain.App.Core;

/// <summary>
/// Imágenes de las preguntas del repaso guardadas en disco (en la app, dentro de FileSystem.CacheDirectory)
/// para verlas sin conexión. Cada imagen se guarda con un nombre derivado de su URL (hash), así ninguna
/// ruta que llegue del servidor elige dónde se escribe. Solo se conservan las del último repaso descargado.
/// </summary>
public sealed class PracticeImageCache(string directory)
{
    private const int MaxParallelDownloads = 4;
    private static readonly string[] KnownExtensions = [".png", ".jpg", ".jpeg", ".webp", ".gif"];

    /// <summary>Carpeta de las imágenes guardadas.</summary>
    public string Directory { get; } = directory;

    /// <summary>Ruta local de la imagen (URL relativa a la API, p. ej. "img/q/p1.png") si ya está guardada.</summary>
    public string? TryGetLocalPath(string? imageUrl)
    {
        var path = PathFor(imageUrl);
        return path is not null && File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Deja en disco las imágenes de <paramref name="imageUrls"/>: descarga las que falten (varias a la vez)
    /// y borra las que ya no usa ningún repaso. Nunca lanza: una imagen que no baja queda sin guardar (esa
    /// pregunta se omite sin conexión). Devuelve cuántas quedaron guardadas.
    /// </summary>
    public async Task<int> SyncAsync(ApiClient api, IEnumerable<string?> imageUrls, CancellationToken ct = default)
    {
        var wanted = imageUrls
            .Where(ApiClient.IsRelativeApiPath)
            .Select(url => url!)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(url => PathFor(url)!, url => url, StringComparer.OrdinalIgnoreCase);

        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            Prune(wanted.Keys);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log(e);
            return 0;
        }

        using var gate = new SemaphoreSlim(MaxParallelDownloads);
        var results = await Task.WhenAll(wanted.Select(async pair =>
        {
            if (File.Exists(pair.Key))
                return true;
            try
            {
                await gate.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return false; // se acabó el tiempo: esta imagen queda para el próximo repaso
            }
            try
            {
                return await DownloadAsync(api, pair.Value, pair.Key, ct);
            }
            finally
            {
                gate.Release();
            }
        }));
        return results.Count(saved => saved);
    }

    /// <summary>Borra todas las imágenes guardadas (al cerrar sesión o borrar la cuenta).</summary>
    public void Clear()
    {
        try
        {
            if (System.IO.Directory.Exists(Directory))
                System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log(e);
        }
    }

    /// <summary>Archivo donde se guarda la imagen: hash de la URL + su extensión (si es una conocida).</summary>
    internal string? PathFor(string? imageUrl)
    {
        if (!ApiClient.IsRelativeApiPath(imageUrl))
            return null;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(imageUrl!)))[..32].ToLowerInvariant();
        var ext = Path.GetExtension(imageUrl!.Split('?', '#')[0]).ToLowerInvariant();
        return Path.Combine(Directory, hash + (KnownExtensions.Contains(ext) ? ext : ".img"));
    }

    private static async Task<bool> DownloadAsync(ApiClient api, string url, string path, CancellationToken ct)
    {
        var temp = path + ".part";
        try
        {
            var bytes = await api.GetImageBytesAsync(url, ct);
            if (bytes is null)
                return false;
            // Primero a un temporal y luego se renombra: nunca queda a la vista una imagen a medio escribir.
            await File.WriteAllBytesAsync(temp, bytes, ct);
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException
                                      or OperationCanceledException)
        {
            Log(e);
            try { File.Delete(temp); } catch (Exception) { /* nada que limpiar */ }
            return false;
        }
    }

    private void Prune(IEnumerable<string> keep)
    {
        var keepSet = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        foreach (var file in System.IO.Directory.EnumerateFiles(Directory))
        {
            if (!keepSet.Contains(file))
                File.Delete(file);
        }
    }

    private static void Log(Exception e) =>
        System.Diagnostics.Debug.WriteLine($"[Repaso] Imágenes: {e.GetType().Name}: {e.Message}");
}
