using System.Diagnostics.CodeAnalysis;

namespace BrainTrain.App.Core;

/// <summary>
/// Enlaces profundos de la app (C9): <c>braintrain://duel/{CODE}</c> abre Duelos con el código cargado.
/// Los declaran el IntentFilter de MainActivity (Android) y CFBundleURLTypes del Info.plist (iOS y Mac);
/// la página web del duelo (GET /d/{CODE} en el servidor) los usa en su botón «Abrir en BrainTrain».
/// </summary>
public static class DeepLinks
{
    public const string Scheme = "braintrain";
    public const string DuelHost = "duel";

    /// <summary>Alfabeto de los códigos de duelo del servidor (DuelService): sin 0/O ni 1/I/L, que se confunden.</summary>
    public const string DuelCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int DuelCodeLength = 6;

    /// <summary>Enlace que abre la app en Duelos con <paramref name="code"/> cargado.</summary>
    public static string DuelLink(string code) => $"{Scheme}://{DuelHost}/{code}";

    /// <summary>
    /// Extrae el código de un enlace <c>braintrain://duel/{CODE}</c>. Cualquier otra cosa (otro esquema,
    /// otra ruta, un código con caracteres que el servidor nunca genera) se rechaza: el enlace puede venir
    /// de cualquier app o página web.
    /// </summary>
    public static bool TryParseDuelCode(string? link, [NotNullWhen(true)] out string? code)
    {
        code = null;
        if (!Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri)
            || !uri.Scheme.Equals(Scheme, StringComparison.OrdinalIgnoreCase)
            || !uri.Host.Equals(DuelHost, StringComparison.OrdinalIgnoreCase))
            return false;

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 1 && TryNormalizeDuelCode(Uri.UnescapeDataString(segments[0]), out code);
    }

    /// <summary>Código en mayúsculas si tiene la forma de los que genera el servidor.</summary>
    public static bool TryNormalizeDuelCode(string? raw, [NotNullWhen(true)] out string? code)
    {
        var candidate = raw?.Trim().ToUpperInvariant();
        code = candidate is { Length: DuelCodeLength } && candidate.All(DuelCodeAlphabet.Contains) ? candidate : null;
        return code is not null;
    }
}

/// <summary>
/// Código de duelo que llegó por enlace y espera a que la pantalla de Duelos lo tome. Si llega sin sesión
/// o en plena partida queda guardado, y Home abre Duelos cuando el jugador vuelve a ella.
/// </summary>
public sealed class DuelInviteInbox
{
    private readonly Lock _lock = new();
    private string? _code;
    private bool _routeClaimed;

    /// <summary>Código pendiente (todavía no lo tomó la pantalla de Duelos).</summary>
    public string? PendingCode
    {
        get { lock (_lock) return _code; }
    }

    /// <summary>Guarda el código de un enlace de duelo. false si el enlace no es de duelo o no es válido.</summary>
    public bool Offer(string? link)
    {
        if (!DeepLinks.TryParseDuelCode(link, out var code))
            return false;
        lock (_lock)
        {
            _code = code;
            _routeClaimed = false; // un enlace nuevo vuelve a pedir que se abra Duelos
        }
        return true;
    }

    /// <summary>
    /// true una sola vez por código pendiente: quien la recibe abre la pantalla de Duelos. Evita que el
    /// enlace (en caliente) y Home (al volver a ella) la abran dos veces.
    /// </summary>
    public bool TryClaimRoute()
    {
        lock (_lock)
        {
            if (_code is null || _routeClaimed)
                return false;
            _routeClaimed = true;
            return true;
        }
    }

    /// <summary>No se pudo abrir Duelos: el código sigue pendiente y Home podrá volver a intentarlo.</summary>
    public void ReleaseRoute()
    {
        lock (_lock) _routeClaimed = false;
    }

    /// <summary>La pantalla de Duelos toma el código (y lo borra). null si no había ninguno.</summary>
    public string? Take()
    {
        lock (_lock)
        {
            var code = _code;
            _code = null;
            _routeClaimed = false;
            return code;
        }
    }
}

/// <summary>
/// Enlaces que acompañan lo que la app comparte (C9): la página web del duelo en el servidor (B6) y la
/// ficha de la app en la tienda (propiedad MSBuild StoreUrl; vacía → se comparte sin enlace).
/// </summary>
public sealed class ShareLinks
{
    public ShareLinks(Uri apiBaseUrl, string? storeUrl = null)
    {
        ApiBaseUrl = ApiEndpoint.NormalizeBaseUrl(apiBaseUrl.ToString());
        StoreUrl = Uri.TryCreate(storeUrl?.Trim(), UriKind.Absolute, out var store)
                   && (store.Scheme == Uri.UriSchemeHttps || store.Scheme == Uri.UriSchemeHttp)
            ? store
            : null;
    }

    /// <summary>URL base de la API (con "/" final), donde vive la página del duelo.</summary>
    public Uri ApiBaseUrl { get; }

    /// <summary>Ficha de BrainTrain en la tienda de la plataforma; null si la app se compiló sin StoreUrl.</summary>
    public Uri? StoreUrl { get; }

    /// <summary>
    /// <c>{ApiBaseUrl}d/{CODE}</c>: página liviana que abre la app en ese duelo o lleva a la tienda. Se
    /// comparte este enlace (https) y no el braintrain:// porque las apps de chat solo enlazan http(s).
    /// </summary>
    public Uri DuelPage(string code) =>
        new(ApiBaseUrl, "d/" + Uri.EscapeDataString(code.Trim().ToUpperInvariant()));
}
