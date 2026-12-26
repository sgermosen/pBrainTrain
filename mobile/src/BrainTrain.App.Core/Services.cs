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
/// A purchase as its store tells it. What each one puts in it:
/// GooglePlay → TransactionId = orderId, Receipt = purchaseToken;
/// AppStore → TransactionId = transactionId of StoreKit, Receipt = signed JWS of the transaction (or "").
/// </summary>
public sealed record PlatformPurchase(string Platform, string TransactionId, string Receipt)
{
    /// <summary>What was bought: a recovered purchase has nobody else to say it.</summary>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// The payment is not confirmed yet (cash in Play, "Ask to Buy" in iOS): nothing is given for it until the store,
    /// asked again later, says that it is charged.
    /// </summary>
    public bool IsPending { get; init; }

    /// <summary>The store already knows that what is owned for good was given. Only Google says it.</summary>
    public bool IsAcknowledged { get; init; }
}

/// <summary>
/// The products of the old pages, that the server gives, live in the same store account as those of the game, that the
/// page of the game gives. Neither side may send, close or give what belongs to the other.
/// </summary>
public static class ClassicProducts
{
    public static bool Has(string productId) => productId.StartsWith("braintrain.", StringComparison.Ordinal);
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
/// The store of the phone (Google Play Billing / StoreKit 2; in Debug, made-up purchases). A purchase is closed ONLY
/// after what was bought is given and safe, so that nothing that breaks halfway takes the money and gives nothing.
/// </summary>
public interface IPlatformPurchaser
{
    /// <summary>Opens the payment screen of the store. null = the user cancelled.</summary>
    /// <exception cref="PurchaseFailedException">The store could not finish the purchase.</exception>
    Task<PlatformPurchase?> BuyAsync(string productId, CancellationToken ct = default);

    /// <summary>Closes a purchase that is used up (consumed on Android, finished on iOS): it can be bought again.</summary>
    /// <exception cref="PurchaseFailedException">The store could not close it: it stays open and is found again.</exception>
    Task FinalizeAsync(PlatformPurchase purchase, CancellationToken ct = default);

    /// <summary>
    /// Tells the store that what is owned for good was given. It stays owned: another phone of the same person finds it.
    /// Google gives the money back after three days without this.
    /// </summary>
    /// <exception cref="PurchaseFailedException">The store could not take note: it stays open and is found again.</exception>
    Task AcknowledgeAsync(PlatformPurchase purchase, CancellationToken ct = default);

    /// <summary>Precio local de la tienda por id de producto (p. ej. "RD$ 59.00"). Nunca lanza: sin datos, vacío.</summary>
    Task<IReadOnlyDictionary<string, string>> GetLocalizedPricesAsync(IEnumerable<string> productIds, CancellationToken ct = default);

    /// <summary>
    /// Compras pagadas que aún no se cerraron (la app se cerró o falló la red antes del canje).
    /// Nunca lanza: si la tienda no responde, devuelve una lista vacía.
    /// </summary>
    Task<IReadOnlyList<PlatformPurchase>> GetUnfinishedPurchasesAsync(CancellationToken ct = default);

    /// <summary>Everything that this person has in the store: pending, charged and not closed, and owned for good.</summary>
    /// <param name="restore">
    /// The player asked for it with a button. Apple looks again in its servers then, and may ask for the password, so it
    /// is never done without that.
    /// </param>
    /// <exception cref="PurchaseFailedException">The store did not answer, which is not the same as having nothing.</exception>
    Task<IReadOnlyList<PlatformPurchase>> GetPurchasesAsync(bool restore, CancellationToken ct = default);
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

/// <summary>Who will see an ad: <see cref="AdTreatment"/> says what is asked for each one.</summary>
public enum AdAudience
{
    /// <summary>The old pages, that do not know who plays: everybody is treated as a child.</summary>
    Child,
    /// <summary>13 to 17, said by the player in the game.</summary>
    Teen,
    /// <summary>18 or more, said by the player in the game.</summary>
    Adult
}

/// <summary>
/// What each request says of the person who will see the ad. Ads are never personalised and never rated above G, for
/// anybody, so that is not here.
/// </summary>
public readonly record struct AdTreatment(bool ChildDirected, bool UnderAgeOfConsent)
{
    public static AdTreatment For(AdAudience audience) => audience switch
    {
        AdAudience.Adult => new(ChildDirected: false, UnderAgeOfConsent: false),
        AdAudience.Teen => new(ChildDirected: false, UnderAgeOfConsent: true),
        _ => new(ChildDirected: true, UnderAgeOfConsent: true)
    };
}

/// <summary>
/// Ads (AdMob). The old pages never show them to who does not see any (Premium): they pass <c>ProfileDto.ShowAds</c>.
/// Their rewarded video travels with server-side verification (SSV) and the id of the profile, and the server gives the
/// life when the signed notice of AdMob arrives. The videos of the game have no server behind.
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

    /// <summary>
    /// Loads a video of the game ahead, if there is none waiting. Returns at once and never throws. The first call is
    /// what starts the ads SDK for the game, so it must not come before the player has said their age.
    /// </summary>
    void PrepareVideo(AdAudience audience);

    /// <summary>Shows a video of the game, loading it first if none was waiting. Never throws. One at a time.</summary>
    /// <param name="showing">The video covers the screen from now on. Called on the UI thread.</param>
    /// <param name="earned">It has been watched, and it may still be on the screen: the app can die before it closes. On any thread.</param>
    /// <param name="hurry">The player does not wait any longer. It only counts until <paramref name="showing"/>: a video that comes late is not shown, and waits for the next time.</param>
    Task<RewardedAdResult> ShowVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry);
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
