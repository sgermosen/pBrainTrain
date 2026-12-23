using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Services;

/// <summary>
/// Borrado de cuenta a pedido del usuario (lo exigen Google Play y App Store). En una sola
/// transacción borra al usuario y todo lo suyo: partidas, estadísticas por categoría, retos
/// diarios, logros, refresh tokens, tokens de push, códigos (recuperar contraseña, portal) y
/// recompensas de anuncios verificadas por AdMob. Las
/// misiones del día, la racha, las vidas y los avatares comprados viven en la fila del usuario.
///
/// Decisiones:
///  • Duels: the ones without anybody else (waiting for a rival, or whose rival deleted the account too) are
///    deleted. In the others the player becomes null and the other one sees "Jugador eliminado". If it was in
///    progress, a deleted rival loses it at once (<see cref="DuelRules"/>); the score of a deleted challenger,
///    who had already played, still counts.
///  • Recibos de pago: se conservan anonimizados (UserId = null). No guardan datos personales
///    (producto, id de transacción de la tienda, hash del recibo, fecha y lo otorgado) y hacen
///    falta para que esa misma compra no se pueda canjear de nuevo en otra cuenta y para la
///    contabilidad y los reembolsos de las ventas. La integridad referencial lo permite: la
///    clave foránea es ON DELETE SET NULL.
/// </summary>
public sealed class AccountService(AppDbContext db, ILogger<AccountService> logger)
{
    public async Task DeleteAsync(long userId, string? password, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        // With an email, the password confirms that it is the owner (the phone may have been left signed
        // in). A guest has no password: the session is enough.
        if (user.Email is not null && !AuthService.PasswordMatches(user, password))
            throw new GameError(400, "invalid_password", "La contraseña no es correcta.");

        // Again after a deadlock: a game of this player may be in the middle of its save, on another device
        // or because the app has just sent it.
        await ConcurrencyRetry.RunAsync(db, async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            await db.Duels
                .Where(d => (d.ChallengerUserId == userId && d.OpponentUserId == null)
                            || (d.OpponentUserId == userId && d.ChallengerUserId == null))
                .ExecuteDeleteAsync(ct);
            await db.Duels.Where(d => d.ChallengerUserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.ChallengerUserId, (long?)null), ct);
            await db.Duels.Where(d => d.OpponentUserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.OpponentUserId, (long?)null), ct);

            await db.PurchaseReceipts.Where(r => r.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, (long?)null), ct);

            await db.GameSessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserCategoryStats.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
            await db.DailyChallengeEntries.Where(d => d.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserAchievements.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
            await db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
            await db.DeviceTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
            await db.AuthCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
            await db.AdRewardGrants.Where(g => g.UserId == userId).ExecuteDeleteAsync(ct);
            var deleted = await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct);

            await tx.CommitAsync(ct);
            return deleted;
        }, ct);
        logger.LogInformation("Cuenta {UserId} borrada a pedido del usuario", userId);
    }
}
