namespace BrainTrain.Api;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    /// <summary>Clave HS256. En producción SIEMPRE vía variable de entorno Jwt__Key.</summary>
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "braintrain";
    public string Audience { get; set; } = "braintrain-app";
    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 60;
}

public sealed class GameOptions
{
    public const string Section = "Game";

    public int QuestionsPerSession { get; set; } = 7;
    public int MaxLives { get; set; } = 5;
    public int LifeRegenMinutes { get; set; } = 30;
    public int RefillCoinCost { get; set; } = 100;

    /// <summary>Beneficios Premium: solo conveniencia (más vidas, regeneración rápida) — nunca ventaja competitiva.</summary>
    public int PremiumMaxLives { get; set; } = 8;
    public int PremiumLifeRegenMinutes { get; set; } = 20;

    /// <summary>Vidas máximas por día canjeables viendo anuncios recompensados.</summary>
    public int AdRewardLivesPerDay { get; set; } = 5;

    /// <summary>Tope diario de XP obtenible por minijuegos (anti-farmeo del leaderboard).</summary>
    public int MinigameDailyXpCap { get; set; } = 300;

    /// <summary>Sesiones de enfoque: XP simbólico (no farmeable) y duración mínima real.</summary>
    public int FocusXpPerSession { get; set; } = 10;
    public int FocusDailyXpCap { get; set; } = 30;
    public int FocusMinSeconds { get; set; } = 180;

    /// <summary>XP por respuesta correcta = XpPerDifficulty * dificultad(1..5).</summary>
    public int XpPerDifficulty { get; set; } = 10;
    public int PerfectBonusXp { get; set; } = 25;
    public int PerfectBonusCoins { get; set; } = 5;
    public int SessionCompleteCoins { get; set; } = 2;
    public int DailyBonusXp { get; set; } = 50;
    public int DailyBonusCoins { get; set; } = 10;
    public int LevelUpCoins { get; set; } = 20;
    public int DailyQuestions { get; set; } = 7;
    public int CatalogCacheMinutes { get; set; } = 15;

    /// <summary>Edad mínima de la sesión antes de aceptar un submit (anti-bot básico).</summary>
    public int MinSessionSeconds { get; set; } = 4;

    /// <summary>Tiempo máximo de vida de una sesión abierta.</summary>
    public int SessionExpiryMinutes { get; set; } = 60;

    /// <summary>
    /// UTC offset of the midnight at which the day of the game changes, for every player: -4 is Santo
    /// Domingo. Deploy a change of this value while both offsets are on the same date.
    /// </summary>
    public int DayOffsetHours { get; set; } = -4;
}

/// <summary>Anuncios recompensados de AdMob (C5).</summary>
public sealed class AdsOptions
{
    public const string Section = "Ads";

    /// <summary>
    /// true (producción): POST /api/v1/ads/reward-life solo da la vida si AdMob le confirmó el
    /// anuncio al servidor (SSV a /api/v1/ads/ssv). false: le cree a la app, como antes (desarrollo).
    /// </summary>
    public bool RequireSsv { get; set; } = true;

    /// <summary>Claves públicas con que AdMob firma los avisos SSV (se cachean).</summary>
    public string VerifierKeysUrl { get; set; } = "https://www.gstatic.com/admob/reward/verifier-keys.json";
}

public sealed class DuelOptions
{
    public const string Section = "Duels";

    /// <summary>Horas que un duelo puede esperar rival antes de expirar (sin bono para nadie).</summary>
    public int WaitingExpiryHours { get; set; } = 48;
}

public sealed class StoreOptions
{
    public const string Section = "Store";

    /// <summary>Solo para desarrollo/pruebas: acepta recibos con plataforma "Test".</summary>
    public bool AllowTestReceipts { get; set; }

    /// <summary>
    /// Ids of the players who can buy with play money outside development (<see cref="Services.TestPlayers"/>). The
    /// admin panel shows the id of each player.
    /// </summary>
    public List<long> TestPlayerIds { get; set; } = [];

    public List<StoreProduct> Products { get; set; } = [];

    /// <summary>Verificación de compras de Google Play y sus notificaciones de reembolso (RTDN).</summary>
    public GooglePlayStoreOptions GooglePlay { get; set; } = new();

    /// <summary>Verificación de compras del App Store y sus notificaciones de reembolso.</summary>
    public AppStoreOptions AppStore { get; set; } = new();
}

/// <summary>
/// Google Play Developer API. En producción SIEMPRE por variables de entorno
/// (Store__GooglePlay__ServiceAccountJson, …). Sin cuenta de servicio y paquete, las compras de
/// Google Play responden 503 store_googleplay_not_configured.
/// </summary>
public sealed class GooglePlayStoreOptions
{
    /// <summary>JSON completo de la cuenta de servicio con acceso a la app en Play Console (Usuarios y permisos).</summary>
    public string ServiceAccountJson { get; set; } = string.Empty;

    /// <summary>Nombre del paquete Android (com.sgrysoft.braintrain).</summary>
    public string PackageName { get; set; } = string.Empty;

    /// <summary>
    /// Secreto que la suscripción push de Pub/Sub manda en ?token= a
    /// /api/v1/store/notifications/google (notificaciones en tiempo real de Play). Vacío → desactivadas.
    /// </summary>
    public string RtdnToken { get; set; } = string.Empty;
}

/// <summary>
/// App Store Server API con una clave de App Store Connect (Usuarios y acceso → Integraciones →
/// Compras dentro de la app). En producción SIEMPRE por variables de entorno
/// (Store__AppStore__IssuerId, …). Incompleta → 503 store_appstore_not_configured.
/// </summary>
public sealed class AppStoreOptions
{
    public string IssuerId { get; set; } = string.Empty;
    public string KeyId { get; set; } = string.Empty;

    /// <summary>Contenido del .p8 (PEM). En una variable de entorno los saltos de línea pueden ir como \n.</summary>
    public string PrivateKeyP8 { get; set; } = string.Empty;

    /// <summary>Bundle id de la app iOS.</summary>
    public string BundleId { get; set; } = string.Empty;

    /// <summary>
    /// "Production" o "Sandbox". En Production, una transacción que Apple no encuentra se busca en
    /// Sandbox, como indica Apple: así compran la revisión de la App Store y TestFlight.
    /// </summary>
    public string Environment { get; set; } = "Production";

    /// <summary>true = Sandbox, false = Production, null = valor no válido (queda sin configurar).</summary>
    public bool? UsesSandbox => Environment.Trim().ToLowerInvariant() switch
    {
        "sandbox" => true,
        "production" => false,
        _ => null
    };
}

public sealed class StoreProduct
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Lives { get; set; }
    public int Coins { get; set; }

    /// <summary>Días de membresía Premium que otorga (0 = no es membresía).</summary>
    public int PremiumDays { get; set; }

    /// <summary>Precio orientativo para UI; el precio real lo fija la tienda (Play/App Store).</summary>
    public string PriceHint { get; set; } = string.Empty;

    /// <summary>Precio cobrado vía PayPal en el portal web (USD).</summary>
    public decimal PriceUsd { get; set; }
}

public sealed class EmailOptions
{
    public const string Section = "Email";

    public SmtpOptions Smtp { get; set; } = new();
}

/// <summary>
/// Servidor SMTP para los correos de la cuenta (código de recuperación). En producción SIEMPRE por
/// variables de entorno (Email__Smtp__Host, …). Sin Host y From válidos, el envío queda desactivado.
/// </summary>
public sealed class SmtpOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;

    /// <summary>Usuario y contraseña del SMTP; vacíos para un relay sin autenticación.</summary>
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    /// <summary>Remitente: "no-reply@dominio" o "BrainTrain &lt;no-reply@dominio&gt;".</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>STARTTLS (puerto 587). El TLS implícito del puerto 465 no está soportado.</summary>
    public bool UseSsl { get; set; } = true;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535
        && System.Net.Mail.MailAddress.TryCreate(From, out _);
}

/// <summary>Enlaces públicos de la app (página del duelo compartido /d/{code}).</summary>
public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Fichas de Google Play y App Store (https). Vacías → no se muestran.</summary>
    public string PlayStoreUrl { get; set; } = string.Empty;
    public string AppStoreUrl { get; set; } = string.Empty;
}

public sealed class PayPalOptions
{
    public const string Section = "PayPal";

    /// <summary>Credenciales REST de PayPal. En producción SIEMPRE por variables de entorno.</summary>
    public string ClientId { get; set; } = string.Empty;
    public string Secret { get; set; } = string.Empty;

    /// <summary>"live", or "sandbox": play money, which outside development only Store:TestPlayerIds can use.</summary>
    public string Mode { get; set; } = "sandbox";

    /// <summary>
    /// Id of the webhook of the PayPal REST app, subscribed to PAYMENT.CAPTURE.COMPLETED, REFUNDED, REVERSED and
    /// DENIED at /api/v1/paypal/webhook. Empty: the webhook answers 503.
    /// </summary>
    public string WebhookId { get; set; } = string.Empty;
    public string Currency { get; set; } = "USD";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(Secret);
    public bool IsLive => Mode.Trim().Equals("live", StringComparison.OrdinalIgnoreCase);
    public string BaseUrl => IsLive ? "https://api-m.paypal.com" : "https://api-m.sandbox.paypal.com";
}
