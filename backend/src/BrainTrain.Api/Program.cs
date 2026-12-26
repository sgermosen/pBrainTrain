using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using BrainTrain.Api;
using BrainTrain.Api.Endpoints;
using BrainTrain.Api.Services;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging: Serilog, without the noise of the framework ----------
// HttpClient would write the address of every call, which holds the purchase tokens of Google and the device tokens of Apple.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http.HttpClient", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console());

// ---------- Opciones ----------
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
builder.Services.Configure<GameOptions>(builder.Configuration.GetSection(GameOptions.Section));
builder.Services.Configure<DuelOptions>(builder.Configuration.GetSection(DuelOptions.Section));
builder.Services.Configure<AdsOptions>(builder.Configuration.GetSection(AdsOptions.Section));
builder.Services.Configure<StoreOptions>(builder.Configuration.GetSection(StoreOptions.Section));
builder.Services.Configure<PayPalOptions>(builder.Configuration.GetSection(PayPalOptions.Section));
builder.Services.Configure<PushOptions>(builder.Configuration.GetSection(PushOptions.Section));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));

// ---------- Base de datos: SQLite (dev/pruebas) o PostgreSQL (producción) ----------
// El proveedor y la cadena se leen de la configuración final (al crear el primer contexto, no al
// armar el builder): así también valen los que eligen las pruebas de integración, que agregan su
// configuración al construir el host (con BT_TEST_POSTGRES corren contra PostgreSQL).
builder.Services.AddDbContextPool<AppDbContext>((sp, opt) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    if (UsesPostgres(config))
        opt.UseNpgsql(config.GetConnectionString("Postgres"));
    else
        opt.UseSqlite(config.GetConnectionString("Sqlite") ?? "Data Source=braintrain.db");
});

// ---------- Autenticación JWT ----------
const string developmentJwtKey = "dev-only-key-do-not-use-in-production-0123456789"; // anybody can read it in the repository
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32 || jwtKey.Trim() == developmentJwtKey)
{
    if (builder.Environment.IsDevelopment())
        builder.Configuration["Jwt:Key"] = jwtKey = developmentJwtKey;
    else
        throw new InvalidOperationException(
            "Jwt:Key falta, tiene menos de 32 caracteres o es la de desarrollo, que está publicada en el repositorio. "
            + "Define la variable de entorno Jwt__Key con una clave propia: openssl rand -base64 48");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "braintrain",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "braintrain-app",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// ---------- Serialización JSON con source generators (menos CPU y memoria) ----------
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default);
    // Enums travel by name. Without this a number was taken as one, even if it is not the value of any.
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});
// What cannot be read gets the same answer everywhere (GameErrorMiddleware), and not an empty 400 in production.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

// ---------- Caches ----------
builder.Services.AddMemoryCache();
builder.Services.AddOutputCache(o =>
{
    // Contenido público idéntico para todos (categorías, catálogo de tienda).
    // excludeDefaultPolicy: cachea aunque el cliente envíe header Authorization.
    o.AddPolicy("content", p => p.Cache().Expire(TimeSpan.FromMinutes(5)), excludeDefaultPolicy: true);
});

// ---------- Rate limiting: protects the server from abuse and from peaks ----------
// Each player has a limit of their own (UseRateLimiter goes after UseAuthentication), so that a school, a family or
// the customers of an operator who share one address do not use up each other's. As accounts are free, all the players
// of one address together have a ceiling too, much higher.
// The limits are read from the final configuration (when the options are resolved, not when the builder is set up), so
// that the values of the integration tests apply as well.
builder.Services.AddRateLimiter(_ => { });
builder.Services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((o, config) =>
{
    var globalPerMinute = config.GetValue("RateLimiting:GlobalPerMinute", 120);
    var addressPerMinute = config.GetValue("RateLimiting:AddressPerMinute", 1200);
    var authPerMinute = config.GetValue("RateLimiting:AuthPerMinute", 15);
    var purchasesPerMinute = config.GetValue("RateLimiting:PurchasesPerMinute", 20);
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            ctx.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await ctx.HttpContext.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "rate_limited",
            Detail = "Demasiadas solicitudes seguidas. Espera un momento y vuelve a intentarlo."
        }, ct);
    };
    // In this order: what a player sends over their own limit does not count against the address.
    o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        SlidingMinute(EndpointHelpers.RateLimitPartitionKey, globalPerMinute),
        SlidingMinute(EndpointHelpers.ClientAddress, addressPerMinute));
    // Much stricter, and always per address: signing in is where passwords are guessed, with hardly ever a session,
    // and every purchase makes the server ask the store, whose answers are rationed for the whole game.
    o.AddPolicy("auth", ctx => FixedMinute(ctx, authPerMinute));
    o.AddPolicy("purchases", ctx => FixedMinute(ctx, purchasesPerMinute));

    static PartitionedRateLimiter<HttpContext> SlidingMinute(Func<HttpContext, string> partition, int permits) =>
        PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetSlidingWindowLimiter(
            partition(ctx),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    static RateLimitPartition<string> FixedMinute(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            EndpointHelpers.ClientAddress(ctx),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
});
builder.Services.AddSingleton<AccountLimits>();

// ---------- Compresión de respuestas (JSON comprime ~80%) ----------
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});

// ---------- Servicios de la aplicación ----------
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GameClock>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<QuestionCatalog>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<GameService>();
builder.Services.AddScoped<AchievementService>();
builder.Services.AddScoped<RewardService>();
builder.Services.AddScoped<StoreService>();
builder.Services.AddSingleton<TestPlayers>();
// Verificación de recibos con Google Play y el App Store (C2). Los verificadores guardan sus tokens
// de acceso: se crean una vez, cada uno con su HttpClient, dentro del verificador único.
builder.Services.AddSingleton(_ => AppleRootCertificates.AppleRootCaG3());
builder.Services.AddSingleton<AppleSignedDataVerifier>();
builder.Services.AddHttpClient<GooglePlayPurchaseVerifier>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<AppStorePurchaseVerifier>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IPurchaseVerifier>(sp => new PurchaseVerifier(
    sp.GetRequiredService<GooglePlayPurchaseVerifier>(),
    sp.GetRequiredService<AppStorePurchaseVerifier>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<StoreOptions>>(),
    sp.GetRequiredService<ILogger<PurchaseVerifier>>()));
builder.Services.AddScoped<MinigameService>();
builder.Services.AddScoped<FocusService>();
builder.Services.AddScoped<QuestService>();
builder.Services.AddScoped<LeagueService>();
builder.Services.AddScoped<DuelService>();
builder.Services.AddScoped<PayPalCheckoutService>();
// Reembolsos y anulaciones (C3): avisos de Google Play, del App Store y de PayPal.
builder.Services.AddScoped<StoreNotificationService>();
builder.Services.AddScoped<PayPalWebhookService>();
// Anuncios recompensados verificados por AdMob (C5): claves públicas cacheadas y recompensas SSV.
builder.Services.AddHttpClient<HttpAdMobKeySource>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<IAdMobKeySource>(sp => sp.GetRequiredService<HttpAdMobKeySource>());
builder.Services.AddSingleton<AdMobSsvVerifier>();
builder.Services.AddScoped<AdRewardService>();
// Push (C6): FCM para Android y APNs (HTTP/2) para iOS; PushService elige el canal por la
// plataforma del dispositivo. Un canal sin configurar queda desactivado sin afectar al otro.
builder.Services.AddHttpClient<FcmPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<ApnsPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IPushChannel>(sp => sp.GetRequiredService<FcmPushSender>());
builder.Services.AddSingleton<IPushChannel>(sp => sp.GetRequiredService<ApnsPushSender>());
builder.Services.AddSingleton<PushService>();
builder.Services.AddHostedService<StreakReminderService>();
// Correos de la cuenta (código de recuperación): se encolan y los envía EmailDispatcher.
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddHostedService<EmailDispatcher>();
builder.Services.AddHttpClient<HttpPayPalGateway>();
builder.Services.AddSingleton<IPayPalGateway>(sp =>
    sp.GetRequiredService<HttpPayPalGateway>());

// Imágenes de preguntas subidas desde el admin: Admin:ImagesPath o, por defecto, wwwroot/img/q.
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    var seedImages = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "img", "q");
    var custom = sp.GetRequiredService<IConfiguration>()["Admin:ImagesPath"];
    return new QuestionImageStore(string.IsNullOrWhiteSpace(custom) ? seedImages : custom, seedImages);
});

builder.Services.AddHealthChecks().AddCheck<DbHealthCheck>("database");
builder.Services.AddScoped<DbHealthCheck>();

// Detrás de nginx: respeta X-Forwarded-For/Proto para IPs reales y rate limiting correcto.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

// Cuerpos pequeños: la API solo recibe JSON compactos.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 64 * 1024);

var app = builder.Build();

// ---------- Migración y seed al arrancar ----------
if (app.Configuration.GetValue("Database:AutoMigrate", true))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // PostgreSQL (producción) aplica las migraciones; SQLite (dev/pruebas) crea el esquema del modelo.
    if (UsesPostgres(app.Configuration))
        await db.Database.MigrateAsync();
    else
        await db.Database.EnsureCreatedAsync();

    if (app.Configuration.GetValue("Database:SeedOnStartup", true))
        await SeedService.SeedAsync(db, app.Environment.ContentRootPath,
            scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
}

if (app.Configuration["Admin:Key"] is { Length: > 0 } adminKey && !AdminKeyPolicy.IsSecure(adminKey))
    app.Logger.LogWarning(
        "Admin__Key es insegura (menos de {Min} caracteres o el valor de ejemplo de la guía): el panel de administración queda desactivado",
        AdminKeyPolicy.MinLength);
if (app.Configuration["Store:GooglePlay:RtdnToken"] is { Length: > 0 } rtdnToken && !RtdnTokenPolicy.IsSecure(rtdnToken))
    app.Logger.LogWarning(
        "Store__GooglePlay__RtdnToken no sirve (menos de {Min} caracteres o el valor de ejemplo de la guía): los avisos de reembolso de Google Play quedan desactivados",
        RtdnTokenPolicy.MinLength);
if (!app.Environment.IsDevelopment()
    && app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PayPalOptions>>().Value is { IsConfigured: true, IsLive: false })
    app.Logger.LogWarning(
        "PayPal está en su sandbox (PayPal__Mode): el dinero es de mentira y solo pueden pagar los jugadores de Store__TestPlayerIds");

app.UseForwardedHeaders();
app.UseResponseCompression();
// Portal web de pagos (wwwroot/portal), panel admin, borrado de cuenta e imágenes de preguntas.
// nosniff: una imagen subida nunca se interpreta como HTML aunque sus bytes lo intenten.
var staticHeaders = new Action<Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext>(c =>
    c.Context.Response.Headers.XContentTypeOptions = "nosniff");
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = staticHeaders });
// Imágenes subidas a otra carpeta (Admin:ImagesPath): también se sirven en /img/q.
var questionImages = app.Services.GetRequiredService<QuestionImageStore>();
if (questionImages.IsSeparateFromWebRoot)
{
    Directory.CreateDirectory(questionImages.UploadDirectory);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(questionImages.UploadDirectory),
        RequestPath = QuestionImageStore.RequestPath,
        OnPrepareResponse = staticHeaders
    });
}
app.Use(EndpointHelpers.GameErrorMiddleware);
app.UseAuthentication();
// Después de autenticar (para repartir el cupo por usuario) y antes de autorizar: así las
// peticiones sin token a endpoints protegidos también consumen el cupo de su IP en vez de
// colarse sin límite hasta el 401.
app.UseRateLimiter();
app.UseAuthorization();
app.UseOutputCache();

app.MapGet("/", (IWebHostEnvironment env) =>
    Results.Ok(new ApiInfoDto("BrainTrain API", "1.0.0", env.EnvironmentName)));
app.MapHealthChecks("/health");

app.MapAuth();
app.MapMe();
app.MapGame();
app.MapContent();
app.MapStore();
app.MapExtras();
app.MapSocial();
app.MapAdmin();
app.MapGet("/portal", () => Results.Redirect("/portal/index.html"));
app.MapGet("/admin", () => Results.Redirect("/admin/index.html"));
// Borrar la cuenta desde la web (B1): es la URL que piden Google Play y App Store, sin redirección.
app.MapGet("/account/delete", (IWebHostEnvironment env) =>
{
    var page = env.WebRootFileProvider.GetFileInfo("account/delete.html");
    return page.Exists ? Results.Stream(page.CreateReadStream(), "text/html; charset=utf-8") : Results.NotFound();
});

app.Run();

// Database:Provider = "postgres" → PostgreSQL; cualquier otro valor (o ninguno) → SQLite.
static bool UsesPostgres(IConfiguration config) =>
    string.Equals(config["Database:Provider"], "postgres", StringComparison.OrdinalIgnoreCase);

/// <summary>Health check ligero: una consulta mínima a la base.</summary>
public sealed class DbHealthCheck(AppDbContext db) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context, CancellationToken ct = default)
        => await db.Database.CanConnectAsync(ct)
            ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy()
            : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("Sin conexión a la base de datos");
}

// Necesario para WebApplicationFactory en las pruebas de integración.
public partial class Program;
