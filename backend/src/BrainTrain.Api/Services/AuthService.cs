using System.Globalization;
using System.Security.Cryptography;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed class AuthService(
    AppDbContext db,
    TokenService tokens,
    AccountLimits limits,
    GameClock clock,
    IOptions<GameOptions> gameOptions,
    IEmailSender emailSender,
    EmailQueue emailQueue,
    ILogger<AuthService> logger)
{
    private static readonly PasswordHasher<User> Hasher = new();
    private readonly GameOptions _game = gameOptions.Value;

    // ----- Recuperar contraseña: código de 6 dígitos por correo -----
    internal static readonly TimeSpan ResetCodeLifetime = TimeSpan.FromMinutes(15);
    internal const int ResetCodeMaxAttempts = 5;
    /// <summary>Anti-spam y anti-fuerza bruta por cuenta: un correo por minuto y hasta 5 por hora.</summary>
    internal static readonly TimeSpan ResetCodeCooldown = TimeSpan.FromMinutes(1);
    internal const int ResetCodesPerHour = 5;

    // ----- Entrar al portal web con un código de la app -----
    internal static readonly TimeSpan PortalCodeLifetime = TimeSpan.FromMinutes(10);
    internal const int PortalCodeLength = 8;

    /// <param name="address">Where the request comes from (<see cref="AccountLimits"/>).</param>
    public async Task<AuthResponse> RegisterAsync(RegisterRequest req, string address, CancellationToken ct)
    {
        ValidateCredentials(req.Email, req.Password);
        var displayName = DisplayNames.Validate(req.DisplayName);
        var email = req.Email.Trim().ToLowerInvariant();

        var counted = false;
        var user = await ConcurrencyRetry.RunAsync(db, async () =>
        {
            if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct))
                throw new GameError(409, "email_taken", "Ese correo ya está registrado.");

            if (!counted) limits.CountNewAccount(address);
            counted = true;
            var created = NewUser(displayName);
            created.Email = email;
            created.PasswordHash = Hasher.HashPassword(created, req.Password);
            db.Users.Add(created);
            await db.SaveChangesAsync(ct);
            return created;
        }, ct);
        return await IssueAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var email = NormalizeEmail(req.Email);
        limits.RequirePasswordTry(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || !PasswordMatches(user, req.Password))
        {
            limits.CountWrongPassword(email);
            throw new GameError(401, "bad_credentials", "Correo o contraseña incorrectos.");
        }
        return await IssueAsync(user, ct);
    }

    /// <summary>
    /// Playing without an account: creates, or gets back, the guest of this device, who can move up to
    /// email and password later. It only gets GUESTS back: an account with an email is entered with its
    /// password, not by tapping "play as a guest" on that phone.
    /// </summary>
    /// <param name="address">Where the request comes from (<see cref="AccountLimits"/>).</param>
    public async Task<AuthResponse> GuestAsync(GuestRequest req, string address, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.DeviceId) || req.DeviceId.Length is < 8 or > 128)
            throw new GameError(400, "bad_device", "Identificador de dispositivo inválido.");

        var counted = false;
        var user = await ConcurrencyRetry.RunAsync(db, async () =>
        {
            if (await db.Users.FirstOrDefaultAsync(u => u.DeviceId == req.DeviceId && u.IsGuest, ct) is { } known)
                return known;

            // UpgradeAsync lets go of the DeviceId and the ErroresYSeedKeys migration cleaned the older
            // rows. If a registered account still held it, the unique index would reject the new guest.
            await db.Users.Where(u => u.DeviceId == req.DeviceId && !u.IsGuest)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.DeviceId, (string?)null)
                    .SetProperty(u => u.Version, u => u.Version + 1), ct);

            var created = NewUser(DisplayNames.Clean(req.DisplayName).Length == 0
                ? DisplayNames.RandomPlayerName()
                : DisplayNames.Validate(req.DisplayName));
            created.DeviceId = req.DeviceId;
            created.IsGuest = true;
            if (!counted) limits.CountNewAccount(address);
            counted = true;
            db.Users.Add(created);
            await db.SaveChangesAsync(ct);
            return created;
        }, ct);
        return await IssueAsync(user, ct);
    }

    /// <summary>Turns a guest into a full account that keeps all its progress.</summary>
    public async Task<AuthResponse> UpgradeAsync(long userId, UpgradeRequest req, CancellationToken ct)
    {
        ValidateCredentials(req.Email, req.Password);
        var email = req.Email.Trim().ToLowerInvariant();

        var user = await ConcurrencyRetry.RunAsync(db, async () =>
        {
            var guest = await db.Users.FindAsync([userId], ct)
                        ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
            if (!guest.IsGuest)
                throw new GameError(409, "not_guest", "La cuenta ya está registrada.");
            // The account becomes permanent with the name it already has, which may be older than the
            // moderation: it is fixed in the profile and tried again.
            DisplayNames.EnsureAllowed(guest.DisplayName,
                "Tu nombre actual no está permitido. Cámbialo en tu perfil y vuelve a crear la cuenta.");
            if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email && u.Id != userId, ct))
                throw new GameError(409, "email_taken", "Ese correo ya está registrado.");

            guest.Email = email;
            guest.PasswordHash = Hasher.HashPassword(guest, req.Password);
            guest.IsGuest = false;
            guest.DeviceId = null; // the phone can have a new guest
            await db.SaveChangesAsync(ct);
            return guest;
        }, ct);
        return await IssueAsync(user, ct);
    }

    /// <summary>
    /// Cierra la sesión: revoca ese refresh token (solo si es del usuario) o, con AllDevices,
    /// todos los suyos. Idempotente y sin revelar nada: siempre termina bien. El access token
    /// vigente caduca solo (dura AccessTokenMinutes).
    /// </summary>
    public async Task LogoutAsync(long userId, LogoutRequest req, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var tokens = db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null);
        if (!req.AllDevices)
        {
            if (string.IsNullOrEmpty(req.RefreshToken)) return;
            var hash = TokenService.Hash(req.RefreshToken);
            tokens = tokens.Where(t => t.TokenHash == hash);
        }
        await tokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, (DateTime?)now), ct);
    }

    /// <summary>Rotación de refresh tokens: el usado se revoca y se emite uno nuevo.</summary>
    public async Task<AuthResponse> RefreshAsync(RefreshRequest req, CancellationToken ct)
    {
        var hash = TokenService.Hash(req.RefreshToken ?? string.Empty);
        var stored = await db.RefreshTokens.Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null || !stored.IsActive || stored.User is null)
            throw new GameError(401, "bad_refresh", "Sesión expirada. Inicia sesión de nuevo.");

        stored.RevokedAtUtc = DateTime.UtcNow;
        return await IssueAsync(stored.User, ct);
    }

    // ------------------------------------------------------------- recuperar contraseña

    /// <summary>
    /// Envía (en segundo plano) un código de 6 dígitos al correo, si es de una cuenta. Nunca
    /// revela si el correo existe: el endpoint responde 202 en todos los casos. Un código nuevo
    /// reemplaza al anterior; si se pidió hace menos de un minuto, o ya van 5 en la última hora,
    /// no se envía otro (el vigente sigue sirviendo).
    /// </summary>
    public async Task ForgotPasswordAsync(ForgotPasswordRequest req, string language, CancellationToken ct)
    {
        if (!emailSender.IsConfigured)
            throw new GameError(503, "email_not_configured",
                "La recuperación de contraseña por correo no está disponible por ahora.");
        var email = NormalizeEmail(req.Email);

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Email == email)
            .Select(u => new { u.Id, u.DisplayName })
            .FirstOrDefaultAsync(ct);
        if (user is null)
            return;

        var now = DateTime.UtcNow;
        var hourAgo = now.AddHours(-1);
        var recent = await db.AuthCodes.AsNoTracking()
            .Where(c => c.UserId == user.Id && c.Purpose == AuthCodePurpose.PasswordReset && c.CreatedAtUtc > hourAgo)
            .Select(c => c.CreatedAtUtc)
            .ToListAsync(ct);
        if (recent.Count >= ResetCodesPerHour || recent.Any(t => now - t < ResetCodeCooldown))
        {
            logger.LogInformation("Código de recuperación de la cuenta {UserId} no reenviado: límite de envíos", user.Id);
            return;
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        await ReplaceCodesAsync(user.Id, AuthCodePurpose.PasswordReset, now, ct);
        db.AuthCodes.Add(new AuthCode
        {
            UserId = user.Id,
            Purpose = AuthCodePurpose.PasswordReset,
            CodeHash = tokens.HashAuthCode(ResetCodeInput(user.Id, code)),
            CreatedAtUtc = now,
            ExpiresAtUtc = now + ResetCodeLifetime
        });
        await db.SaveChangesAsync(ct);

        var message = AccountEmails.PasswordReset(email, user.DisplayName, code, language,
            (int)ResetCodeLifetime.TotalMinutes);
        if (!emailQueue.TryEnqueue(message))
            logger.LogWarning("Cola de correos llena: no se envió el código de recuperación de la cuenta {UserId}", user.Id);
    }

    /// <summary>
    /// Changes the password with the code of the email and signs in. A code lasts 15 minutes and 5 attempts
    /// (the fifth failure already answers too_many_attempts). The change closes every open session by
    /// revoking all the refresh tokens.
    /// </summary>
    public async Task<AuthResponse> ResetPasswordAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        ValidatePassword(req.NewPassword);
        var email = (req.Email ?? string.Empty).Trim().ToLowerInvariant();
        var code = (req.Code ?? string.Empty).Replace(" ", "", StringComparison.Ordinal).Trim();

        var userId = email.Length == 0
            ? 0
            : await db.Users.AsNoTracking().Where(u => u.Email == email).Select(u => u.Id).FirstOrDefaultAsync(ct);
        if (userId == 0)
            throw InvalidResetCode(); // the same error as a wrong code: it does not tell whether the email exists

        var now = DateTime.UtcNow;
        var row = await db.AuthCodes.AsNoTracking()
            .Where(c => c.UserId == userId && c.Purpose == AuthCodePurpose.PasswordReset && c.UsedAtUtc == null)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (row is null)
            throw InvalidResetCode();
        if (row.Attempts >= ResetCodeMaxAttempts)
            throw TooManyAttempts();
        if (row.ExpiresAtUtc <= now)
            throw new GameError(400, "code_expired", "El código venció. Pide uno nuevo.");

        // Takes the attempt atomically: two requests at once cannot go over the limit.
        var reserved = await db.AuthCodes
            .Where(c => c.Id == row.Id && c.UsedAtUtc == null && c.Attempts < ResetCodeMaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Attempts, c => c.Attempts + 1), ct);
        if (reserved == 0)
            throw TooManyAttempts();

        if (!tokens.AuthCodeMatches(row.CodeHash, ResetCodeInput(userId, code)))
            throw row.Attempts + 1 >= ResetCodeMaxAttempts ? TooManyAttempts() : InvalidResetCode();

        // Only this part runs again after a conflict (the player may be playing on another device): the
        // attempt has already been counted.
        return await ConcurrencyRetry.RunAsync(db, async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var consumed = await db.AuthCodes
                .Where(c => c.Id == row.Id && c.UsedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAtUtc, (DateTime?)now), ct);
            if (consumed == 0)
                throw InvalidResetCode(); // another request has just used it

            var user = await db.Users.FindAsync([userId], ct) ?? throw InvalidResetCode();
            user.PasswordHash = Hasher.HashPassword(user, req.NewPassword);
            await db.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, (DateTime?)now), ct);
            var response = await IssueAsync(user, ct);
            await tx.CommitAsync(ct);
            return response;
        }, ct);
    }

    // ------------------------------------------------------------- código del portal web

    /// <summary>
    /// Código para entrar al portal web (/portal) desde la app sin contraseña: así un invitado
    /// también puede comprar en la web. 8 caracteres del alfabeto de duelos (31^8 ≈ 8,5·10^11
    /// combinaciones), 10 minutos, un solo uso; uno nuevo invalida el anterior.
    /// </summary>
    public async Task<PortalCodeResponse> CreatePortalCodeAsync(long userId, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId, ct))
            throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = DateTime.UtcNow;
        await ReplaceCodesAsync(userId, AuthCodePurpose.PortalLogin, now, ct);

        // El canje busca por hash: se descarta (con probabilidad ínfima) un código que coincida
        // con otro vigente de cualquier usuario.
        string code, hash;
        var tries = 0;
        do
        {
            code = RandomNumberGenerator.GetString(DuelService.CodeAlphabet, PortalCodeLength);
            hash = tokens.HashAuthCode(PortalCodeInput(code));
        } while (++tries < 5 && await db.AuthCodes.AsNoTracking().AnyAsync(c =>
                     c.Purpose == AuthCodePurpose.PortalLogin && c.CodeHash == hash && c.UsedAtUtc == null, ct));

        db.AuthCodes.Add(new AuthCode
        {
            UserId = userId,
            Purpose = AuthCodePurpose.PortalLogin,
            CodeHash = hash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now + PortalCodeLifetime
        });
        await db.SaveChangesAsync(ct);
        return new PortalCodeResponse(code, (int)PortalCodeLifetime.TotalSeconds);
    }

    /// <summary>Canjea el código de la app por una sesión de ese jugador. Vencido, usado o inventado → 400 invalid_code.</summary>
    public async Task<AuthResponse> PortalLoginAsync(PortalLoginRequest req, CancellationToken ct)
    {
        var code = NormalizePortalCode(req.Code) ?? throw InvalidPortalCode();
        var hash = tokens.HashAuthCode(PortalCodeInput(code));
        var now = DateTime.UtcNow;

        var row = await db.AuthCodes.AsNoTracking()
            .Where(c => c.Purpose == AuthCodePurpose.PortalLogin && c.CodeHash == hash
                        && c.UsedAtUtc == null && c.ExpiresAtUtc > now)
            .FirstOrDefaultAsync(ct);
        if (row is null)
            throw InvalidPortalCode();

        // Un solo uso, también si llegan dos canjes a la vez: solo uno lo marca como usado.
        var consumed = await db.AuthCodes
            .Where(c => c.Id == row.Id && c.UsedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAtUtc, (DateTime?)now), ct);
        if (consumed == 0)
            throw InvalidPortalCode();

        var user = await db.Users.FindAsync([row.UserId], ct) ?? throw InvalidPortalCode();
        return await IssueAsync(user, ct);
    }

    /// <summary>Mayúsculas y sin espacios ni guiones ("abcd-efgh" vale); null si no tiene la forma de un código.</summary>
    internal static string? NormalizePortalCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 32) return null;
        var clean = new string(code.Where(c => c is not (' ' or '-')).Select(char.ToUpperInvariant).ToArray());
        return clean.Length == PortalCodeLength && clean.All(c => DuelService.CodeAlphabet.Contains(c)) ? clean : null;
    }

    private static string PortalCodeInput(string code) => "portal|" + code;

    private static GameError InvalidPortalCode() =>
        new(400, "invalid_code", "Código inválido o vencido. Genera uno nuevo en la app.");

    /// <summary>
    /// Los códigos vigentes de ese propósito dejan de valer (uno nuevo los reemplaza) y se borran
    /// los de más de un día del usuario (lo justo para los límites de envío).
    /// </summary>
    private async Task ReplaceCodesAsync(long userId, AuthCodePurpose purpose, DateTime now, CancellationToken ct)
    {
        await db.AuthCodes
            .Where(c => c.UserId == userId && c.Purpose == purpose && c.UsedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAtUtc, (DateTime?)now), ct);
        var dayAgo = now.AddDays(-1);
        await db.AuthCodes
            .Where(c => c.UserId == userId && c.CreatedAtUtc < dayAgo)
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>El hash del código de recuperación incluye al usuario: el mismo código en dos cuentas no coincide.</summary>
    private static string ResetCodeInput(long userId, string code) =>
        string.Create(CultureInfo.InvariantCulture, $"reset|{userId}|{code}");

    private static GameError InvalidResetCode() =>
        new(400, "invalid_code", "El código no es correcto. Revísalo o pide uno nuevo.");

    private static GameError TooManyAttempts() =>
        new(429, "too_many_attempts", "Demasiados intentos con este código. Pide uno nuevo.");

    private async Task<AuthResponse> IssueAsync(User user, CancellationToken ct)
    {
        var (plain, entity) = tokens.CreateRefreshToken(user.Id);
        db.RefreshTokens.Add(entity);

        // Higiene: elimina refresh tokens caducados/revocados del usuario.
        var cutoff = DateTime.UtcNow;
        await db.RefreshTokens
            .Where(t => t.UserId == user.Id && (t.ExpiresAtUtc < cutoff || t.RevokedAtUtc != null))
            .ExecuteDeleteAsync(ct);

        await db.SaveChangesAsync(ct);

        var now = clock.UtcNow;
        return new AuthResponse(
            tokens.CreateAccessToken(user), plain, tokens.AccessTokenSeconds,
            ProfileMapper.ToDto(user, _game, now, clock.DayOf(now)));
    }

    private User NewUser(string displayName)
    {
        var now = clock.UtcNow;
        return new User
        {
            DisplayName = displayName,
            CreatedAtUtc = now,
            Lives = _game.MaxLives,
            LivesUpdatedAtUtc = now,
            Level = 1,
            WeekStartUtc = ProgressionLogic.WeekStart(clock.DayOf(now))
        };
    }

    private static void ValidateCredentials(string email, string password)
    {
        NormalizeEmail(email);
        ValidatePassword(password);
    }

    /// <summary>Correo en minúsculas y sin espacios (así se guarda). 400 bad_email si no parece un correo.</summary>
    private static string NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Length > 256)
            throw new GameError(400, "bad_email", "Correo inválido.");
        return email.Trim().ToLowerInvariant();
    }

    private static void ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            throw new GameError(400, "weak_password", "La contraseña debe tener al menos 8 caracteres.");
    }

    /// <summary>¿La contraseña es la de la cuenta? (false si la cuenta no tiene contraseña).</summary>
    internal static bool PasswordMatches(User user, string? password) =>
        user.PasswordHash is not null && !string.IsNullOrEmpty(password)
        && Hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
}
