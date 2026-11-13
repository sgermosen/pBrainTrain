namespace BrainTrain.App.Core;

/// <summary>Navegación abstraída de MAUI Shell para poder testear ViewModels.</summary>
public interface INavigationService
{
    Task GoToAsync(string route);
    Task GoBackAsync();
}

/// <summary>Recordatorios locales (notificaciones) — pieza clave del hábito diario.</summary>
public interface IReminderScheduler
{
    /// <summary>Programa el recordatorio diario del reto a la hora local indicada.</summary>
    Task ScheduleDailyAsync(TimeSpan localTime, string title, string message);
    Task CancelAllAsync();
    Task<bool> RequestPermissionAsync();
}

/// <summary>Plataformas de pago tal como las entiende el backend (enum StorePlatform como texto).</summary>
public static class StorePlatforms
{
    public const string GooglePlay = "GooglePlay";
    public const string AppStore = "AppStore";
    /// <summary>Sandbox de desarrollo: el backend con Store:AllowTestReceipts acepta el recibo "TEST-OK".</summary>
    public const string Test = "Test";
}

/// <summary>
/// Compra nativa lista para canjear en el servidor. Contrato de recibos:
/// GooglePlay → TransactionId = orderId, Receipt = purchaseToken;
/// AppStore → TransactionId = transactionId de StoreKit, Receipt = JWS firmado de la transacción (o "").
/// </summary>
public sealed record PlatformPurchase(string Platform, string TransactionId, string Receipt)
{
    /// <summary>Producto comprado (hace falta para canjear compras recuperadas).</summary>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// Pago aún sin confirmar (efectivo en Play, "Pedir permiso" en iOS): no se canjea todavía;
    /// se recupera cuando la tienda lo confirme.
    /// </summary>
    public bool IsPending { get; init; }
}

/// <summary>Por qué falló una operación de la tienda nativa.</summary>
public enum PurchaseFailure
{
    /// <summary>La tienda no está disponible (sin Play Store/App Store, sin cuenta o sin conexión con la tienda).</summary>
    StoreUnavailable,
    /// <summary>El producto no existe en la tienda (no creado en Play Console / App Store Connect).</summary>
    ProductUnavailable,
    /// <summary>Ya hay una compra de ese producto sin cerrar: hay que canjearla y consumirla primero.</summary>
    AlreadyOwned,
    /// <summary>El usuario no puede pagar (control parental, restricciones del dispositivo).</summary>
    NotAllowed,
    /// <summary>Error de red hablando con la tienda.</summary>
    Network,
    Unknown
}

/// <summary>Error de la tienda nativa traducido a algo que la app sabe explicar.</summary>
public sealed class PurchaseFailedException(PurchaseFailure reason, string? detail = null, Exception? inner = null)
    : Exception(detail ?? reason.ToString(), inner)
{
    public PurchaseFailure Reason { get; } = reason;
}

/// <summary>
/// Billing nativo (Google Play Billing / StoreKit 2; en Debug, el sandbox del backend).
/// Todos los productos son consumibles: se cierran con <see cref="FinalizeAsync"/> SOLO después de que el
/// servidor confirmó el canje, así una caída a mitad de camino nunca se lleva el dinero sin entregar nada.
/// </summary>
public interface IPlatformPurchaser
{
    /// <summary>Lanza el flujo de compra nativo. null = el usuario canceló.</summary>
    /// <exception cref="PurchaseFailedException">La tienda no pudo completar la compra.</exception>
    Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default);

    /// <summary>
    /// Cierra la compra en la tienda (consumir en Android / terminar la transacción en iOS) para que el
    /// consumible pueda volver a comprarse. Llamar solo cuando el servidor ya la acreditó.
    /// </summary>
    /// <exception cref="PurchaseFailedException">La tienda no pudo cerrarla (se reintenta en la próxima recuperación).</exception>
    Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default);

    /// <summary>Precio local de la tienda por id de producto (p. ej. "RD$ 59.00"). Nunca lanza: sin datos, vacío.</summary>
    Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(IEnumerable<string> productIds, CancellationToken ct = default);

    /// <summary>
    /// Compras pagadas que aún no se cerraron (la app se cerró o falló la red antes del canje).
    /// Nunca lanza: si la tienda no responde, devuelve una lista vacía.
    /// </summary>
    Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default);
}

/// <summary>Resultado de un anuncio recompensado.</summary>
public enum RewardedAdResult
{
    /// <summary>El usuario vio el anuncio completo: toca reclamar la recompensa al servidor.</summary>
    Earned,
    /// <summary>El usuario lo cerró antes de terminar.</summary>
    Dismissed,
    /// <summary>No hubo anuncio (sin conexión, sin inventario, sin consentimiento o sin configurar).</summary>
    Unavailable
}

/// <summary>
/// Anuncios (AdMob). Nunca se muestran a quien no los ve (Premium): los llamadores pasan
/// <c>ProfileDto.ShowAds</c>. El recompensado viaja con verificación del lado del servidor (SSV) y el id
/// del perfil como userId; el servidor otorga la vida al recibir el aviso firmado de AdMob.
/// </summary>
public interface IAdService
{
    /// <summary>Hay unidad banner configurada (el banner va en Home).</summary>
    bool BannerEnabled { get; }

    /// <summary>Hay unidad recompensada configurada ("Vida gratis" de la tienda).</summary>
    bool RewardedEnabled { get; }

    /// <summary>Muestra un recompensado; <paramref name="ssvUserId"/> llega al callback SSV de AdMob como user_id.</summary>
    Task<RewardedAdResult> ShowRewardedAdAsync(string ssvUserId, CancellationToken ct = default);

    /// <summary>
    /// Llamar UNA vez por partida terminada, en la transición al salir de Resultados. Muestra un
    /// intersticial cada N partidas (con un mínimo de tiempo entre ellos) y nunca si
    /// <paramref name="userSeesAds"/> es false.
    /// </summary>
    Task ShowInterstitialIfDueAsync(bool userSeesAds, CancellationToken ct = default);
}

/// <summary>Reproductor de los audios locales de la sección Enfoque (loops + campana).</summary>
public interface IFocusAudioPlayer
{
    Task StartLoopAsync(string assetName);
    Task StopAsync();
    Task PlayChimeAsync();
}

public sealed class NoopFocusAudioPlayer : IFocusAudioPlayer
{
    public Task StartLoopAsync(string assetName) => Task.CompletedTask;
    public Task StopAsync() => Task.CompletedTask;
    public Task PlayChimeAsync() => Task.CompletedTask;
}

/// <summary>Hoja de compartir del sistema (para el reto diario estilo Wordle).</summary>
public interface IShareService
{
    Task ShareTextAsync(string title, string text);
}

public sealed class NoopShareService : IShareService
{
    public string? LastShared { get; private set; }
    public Task ShareTextAsync(string title, string text) { LastShared = text; return Task.CompletedTask; }
}

/// <summary>Efectos de sonido cortos (celebración proporcional, no ruido).</summary>
public enum Sfx { Success, Perfect, Coin, Soft }

public interface ISfxPlayer
{
    Task PlayAsync(Sfx sound);
}

public sealed class NoopSfxPlayer : ISfxPlayer
{
    public Sfx? LastPlayed { get; private set; }
    public Task PlayAsync(Sfx sound) { LastPlayed = sound; return Task.CompletedTask; }
}

/// <summary>Vibración sutil de feedback (refuerzo táctil, no molestia).</summary>
public interface IHaptics
{
    void Click();
    void Success();
}

public sealed class NoopHaptics : IHaptics
{
    public void Click() { }
    public void Success() { }
}

/// <summary>Identidad estable del dispositivo para cuentas de invitado.</summary>
public interface IDeviceIdentity
{
    Task<string> GetDeviceIdAsync();

    /// <summary>
    /// Cambia el identificador por uno nuevo: el próximo «Jugar como invitado» crea un invitado nuevo en
    /// vez de recuperar el anterior de este teléfono. Devuelve el identificador nuevo.
    /// </summary>
    Task<string> RotateAsync();
}

/// <summary>
/// Identificador por instalación guardado en las preferencias ("maui-{GUID}"). Se rota al cerrar la sesión
/// de una cuenta con email y al borrar la cuenta.
/// </summary>
public sealed class DeviceIdentity(IAppPreferences prefs) : IDeviceIdentity
{
    public const string Key = "bt.deviceid";

    public Task<string> GetDeviceIdAsync()
    {
        var id = prefs.Get(Key);
        return string.IsNullOrEmpty(id) ? RotateAsync() : Task.FromResult(id);
    }

    public Task<string> RotateAsync()
    {
        var id = $"maui-{Guid.NewGuid():N}";
        prefs.Set(Key, id);
        return Task.FromResult(id);
    }
}

/// <summary>Abre una página web en el navegador del sistema (portal de compras, política de privacidad).</summary>
public interface ILinkOpener
{
    /// <summary>false si no se pudo abrir (sin navegador o la plataforma lo impidió). Nunca lanza.</summary>
    Task<bool> OpenAsync(Uri url);
}

/// <summary>Portapapeles del sistema (copiar el código del portal).</summary>
public interface IClipboardService
{
    Task SetTextAsync(string text);
}

/// <summary>
/// Estado compartido de la partida en curso entre Quiz y Results.
/// Singleton simple: solo hay una partida activa a la vez.
/// </summary>
public sealed class GameFlow
{
    public StartGameResponse? CurrentGame { get; set; }
    public string Mode { get; set; } = GameModes.Quick;
    public CategoryDto? Category { get; set; }
    public GameResultDto? LastResult { get; set; }
}

/// <summary>Preferencias simples (envuelve MAUI Preferences; diccionario en tests).</summary>
public interface IAppPreferences
{
    string? Get(string key, string? fallback = null);
    void Set(string key, string? value);
}

public sealed class InMemoryPreferences : IAppPreferences
{
    private readonly Dictionary<string, string?> _data = [];
    public string? Get(string key, string? fallback = null) => _data.GetValueOrDefault(key, fallback);
    public void Set(string key, string? value) => _data[key] = value;
}
