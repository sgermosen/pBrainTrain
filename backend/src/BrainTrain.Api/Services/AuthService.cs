using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed class AuthService(
    AppDbContext db,
    TokenService tokens,
    IOptions<GameOptions> gameOptions)
{
    private static readonly PasswordHasher<User> Hasher = new();
    private readonly GameOptions _game = gameOptions.Value;

    public async Task<AuthResponse> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        ValidateCredentials(req.Email, req.Password);
        var displayName = DisplayNames.Validate(req.DisplayName);
        var email = req.Email.Trim().ToLowerInvariant();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct))
            throw new GameError(409, "email_taken", "Ese correo ya está registrado.");

        var user = NewUser(displayName);
        user.Email = email;
        user.PasswordHash = Hasher.HashPassword(user, req.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return await IssueAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user?.PasswordHash is null ||
            Hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
        {
            throw new GameError(401, "bad_credentials", "Correo o contraseña incorrectos.");
        }
        return await IssueAsync(user, ct);
    }

    /// <summary>
    /// Entrada sin fricción: crea (o recupera) una cuenta de invitado ligada al
    /// dispositivo. Clave para que un niño o un adulto empiecen a jugar en
    /// segundos; la cuenta puede ascender a email+contraseña después.
    /// Solo recupera INVITADOS: una cuenta con email se entra con su contraseña (antes,
    /// "Jugar como invitado" en ese teléfono devolvía la cuenta registrada sin pedirla).
    /// </summary>
    public async Task<AuthResponse> GuestAsync(GuestRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.DeviceId) || req.DeviceId.Length is < 8 or > 128)
            throw new GameError(400, "bad_device", "Identificador de dispositivo inválido.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.DeviceId == req.DeviceId && u.IsGuest, ct);
        if (user is null)
        {
            // UpgradeAsync suelta el DeviceId y la migración ErroresYSeedKeys limpió los datos
            // previos; si aun así una cuenta registrada lo retuviera, se libera para no chocar
            // con el índice único al crear el invitado nuevo.
            await db.Users.Where(u => u.DeviceId == req.DeviceId && !u.IsGuest)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeviceId, (string?)null), ct);

            user = NewUser(DisplayNames.Clean(req.DisplayName).Length == 0
                ? DisplayNames.RandomPlayerName()
                : DisplayNames.Validate(req.DisplayName));
            user.DeviceId = req.DeviceId;
            user.IsGuest = true;
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }
        return await IssueAsync(user, ct);
    }

    /// <summary>Convierte una cuenta de invitado en cuenta completa conservando todo el progreso.</summary>
    public async Task<AuthResponse> UpgradeAsync(long userId, UpgradeRequest req, CancellationToken ct)
    {
        ValidateCredentials(req.Email, req.Password);
        var email = req.Email.Trim().ToLowerInvariant();

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        if (!user.IsGuest)
            throw new GameError(409, "not_guest", "La cuenta ya está registrada.");
        // La cuenta pasa a ser permanente con el nombre que ya tiene: también se modera (puede
        // venir de antes de la moderación). Se corrige en el perfil y se vuelve a intentar.
        DisplayNames.EnsureAllowed(user.DisplayName,
            "Tu nombre actual no está permitido. Cámbialo en tu perfil y vuelve a crear la cuenta.");
        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email && u.Id != userId, ct))
            throw new GameError(409, "email_taken", "Ese correo ya está registrado.");

        user.Email = email;
        user.PasswordHash = Hasher.HashPassword(user, req.Password);
        user.IsGuest = false;
        user.DeviceId = null; // ya no es "del dispositivo": el teléfono podrá crear un invitado nuevo
        await db.SaveChangesAsync(ct);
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

        return new AuthResponse(
            tokens.CreateAccessToken(user), plain, tokens.AccessTokenSeconds,
            ProfileMapper.ToDto(user, _game, DateTime.UtcNow));
    }

    private User NewUser(string displayName)
    {
        var now = DateTime.UtcNow;
        return new User
        {
            DisplayName = displayName,
            CreatedAtUtc = now,
            Lives = _game.MaxLives,
            LivesUpdatedAtUtc = now,
            Level = 1,
            WeekStartUtc = ProgressionLogic.WeekStart(DateOnly.FromDateTime(now))
        };
    }

    private static void ValidateCredentials(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Length > 256)
            throw new GameError(400, "bad_email", "Correo inválido.");
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            throw new GameError(400, "weak_password", "La contraseña debe tener al menos 8 caracteres.");
    }
}
