using System.Security.Cryptography;
using System.Text;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

public sealed class StoreService(
    AppDbContext db,
    IPurchaseVerifier verifier,
    IOptions<StoreOptions> storeOptions,
    IOptions<GameOptions> gameOptions)
{
    private readonly StoreOptions _store = storeOptions.Value;
    private readonly GameOptions _game = gameOptions.Value;

    public StoreCatalogDto Catalog() => new(
        _store.Products.Select(p => new StoreProductDto(p.ProductId, p.Name, p.Description, p.Lives, p.Coins, p.PriceHint)).ToList(),
        _game.RefillCoinCost);

    /// <summary>Tope de un recibo (el JWS de StoreKit ronda los 4 KB; el purchaseToken de Play, 200 caracteres).</summary>
    internal const int MaxReceiptLength = 16 * 1024;

    /// <summary>
    /// Canjea una compra de la tienda de la app (C1/C2). Recibo según la plataforma: Google Play,
    /// TransactionId = orderId y Receipt = purchaseToken; App Store, TransactionId = transactionId
    /// de StoreKit y Receipt = su JWS o "" (el servidor le pregunta la transacción a Apple). Una
    /// transacción ya canjeada o reembolsada → 409 duplicate_receipt: la app la da por cerrada.
    /// </summary>
    public async Task<PurchaseResponse> PurchaseAsync(long userId, PurchaseRequest req, CancellationToken ct)
    {
        var product = _store.Products.FirstOrDefault(p => p.ProductId == req.ProductId)
                      ?? throw new GameError(400, "unknown_product", "Producto desconocido.");

        var receipt = req.Receipt ?? "";
        if (string.IsNullOrWhiteSpace(req.TransactionId) || req.TransactionId.Length > 256
            || receipt.Length > MaxReceiptLength
            || (string.IsNullOrWhiteSpace(receipt) && req.Platform != StorePlatform.AppStore))
            throw new GameError(400, "bad_receipt", "Recibo incompleto.");

        // Anti-replay antes de preguntarle a la tienda: un reintento de la app no gasta otra
        // consulta. El índice único (plataforma, transacción) cierra la carrera al acreditar.
        await ThrowIfRedeemedAsync(req.Platform, req.TransactionId, ct);

        var valid = await verifier.VerifyAsync(req.Platform, req.ProductId, req.TransactionId, receipt, ct);
        if (!valid)
            throw new GameError(402, "invalid_receipt", "No se pudo verificar la compra.");

        return await GrantProductAsync(userId, product, req.Platform, req.TransactionId, receipt, ct);
    }

    private async Task ThrowIfRedeemedAsync(StorePlatform platform, string transactionId, CancellationToken ct)
    {
        var existing = await db.PurchaseReceipts.AsNoTracking()
            .Where(r => r.Platform == platform && r.TransactionId == transactionId)
            .Select(r => new { r.RefundedAtUtc })
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
            throw new GameError(409, "duplicate_receipt", existing.RefundedAtUtc is null
                ? "Esta compra ya fue canjeada."
                : "Esta compra fue reembolsada o anulada.");
    }

    /// <summary>
    /// Acredita un producto ya verificado (compra de tienda o captura PayPal)
    /// registrando el recibo con protección anti-replay.
    /// </summary>
    public async Task<PurchaseResponse> GrantProductAsync(
        long userId, StoreProduct product, StorePlatform platform, string transactionId, string receipt, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = DateTime.UtcNow;

        // Materializa la regeneración pendiente antes de sumar vidas compradas.
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _game, now);
        var (lives, anchor, _) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        user.Lives = lives + product.Lives; // las compradas pueden superar el tope
        user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;
        user.Coins += product.Coins;
        if (product.Coins > 0) user.CoinsEarnedTotal += product.Coins;

        // Membresía: extiende desde ahora o desde el vencimiento futuro actual.
        if (product.PremiumDays > 0)
        {
            var from = user.PremiumUntilUtc is { } until && until > now ? until : now;
            user.PremiumUntilUtc = from.AddDays(product.PremiumDays);
        }

        db.PurchaseReceipts.Add(new PurchaseReceipt
        {
            UserId = userId,
            Platform = platform,
            ProductId = product.ProductId,
            TransactionId = transactionId,
            ReceiptHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(receipt))),
            LivesGranted = product.Lives,
            CoinsGranted = product.Coins,
            PremiumDaysGranted = product.PremiumDays,
            PurchasedAtUtc = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Only a stored receipt is a duplicate: on that answer the app closes the purchase in the
            // store and never sends it again. With any other error the purchase must stay open.
            db.ChangeTracker.Clear();
            await ThrowIfRedeemedAsync(platform, transactionId, ct);
            throw;
        }

        return new PurchaseResponse(product.Lives, product.Coins, ProfileMapper.ToDto(user, _game, now));
    }

    /// <summary>
    /// Acredita un producto ya verificado como máximo UNA vez por (plataforma, transacción): si
    /// ya se acreditó a este usuario, devuelve lo que se otorgó entonces sin volver a sumarlo
    /// (reintentos, respuestas perdidas, peticiones simultáneas). Si la transacción la canjeó
    /// otra cuenta → 409 duplicate_receipt.
    /// </summary>
    public async Task<PurchaseResponse> GrantOnceAsync(
        long userId, StoreProduct product, StorePlatform platform, string transactionId, string receipt, CancellationToken ct)
    {
        if (await AlreadyGrantedAsync(userId, platform, transactionId, ct) is { } previous)
            return previous;
        try
        {
            return await GrantProductAsync(userId, product, platform, transactionId, receipt, ct);
        }
        catch (GameError e) when (e.Code == "duplicate_receipt")
        {
            // Carrera: otra petición acreditó esta misma transacción justo antes. Se descarta lo
            // que quedó a medias en el contexto y se responde con lo ya acreditado.
            db.ChangeTracker.Clear();
            var granted = await AlreadyGrantedAsync(userId, platform, transactionId, ct);
            if (granted is null) throw;
            return granted;
        }
    }

    private async Task<PurchaseResponse?> AlreadyGrantedAsync(
        long userId, StorePlatform platform, string transactionId, CancellationToken ct)
    {
        var receipt = await db.PurchaseReceipts.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Platform == platform && r.TransactionId == transactionId, ct);
        if (receipt is null)
            return null;
        if (receipt.RefundedAtUtc is not null)
            throw new GameError(409, "duplicate_receipt", "Esta compra fue reembolsada o anulada.");
        if (receipt.UserId != userId)
            throw new GameError(409, "duplicate_receipt", "Esta compra ya fue canjeada por otra cuenta.");

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        return new PurchaseResponse(receipt.LivesGranted, receipt.CoinsGranted,
            ProfileMapper.ToDto(user, _game, DateTime.UtcNow));
    }

    /// <summary>
    /// Revoca una compra reembolsada o anulada (C3): marca el recibo (RefundedAtUtc) y retira lo
    /// otorgado que el usuario todavía tenga: monedas y vidas sin bajar de 0, y los días de Premium
    /// que queden por delante. Idempotente: un aviso repetido, o varios simultáneos, retiran una sola
    /// vez. Con <paramref name="recordIfUnknown"/>, un reembolso que llega antes de que la compra se
    /// canjee deja la transacción registrada como anulada: ya no se podrá canjear.
    /// </summary>
    public async Task<RevokeOutcome> RevokeAsync(
        StorePlatform platform, string transactionId, string? productId, bool recordIfUnknown, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var receipt = await db.PurchaseReceipts.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Platform == platform && r.TransactionId == transactionId, ct);
            if (receipt is not null)
                return await RevokeReceiptAsync(receipt, ct);
            if (!recordIfUnknown)
                return RevokeOutcome.Unknown;

            var now = DateTime.UtcNow;
            var product = productId ?? "";
            db.PurchaseReceipts.Add(new PurchaseReceipt
            {
                UserId = null,
                Platform = platform,
                ProductId = product.Length > 120 ? product[..120] : product,
                TransactionId = transactionId,
                ReceiptHash = "",
                PurchasedAtUtc = now,
                RefundedAtUtc = now
            });
            try
            {
                await db.SaveChangesAsync(ct);
                return RevokeOutcome.RecordedBeforeRedemption;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Carrera: justo ahora se canjeó (o se registró) esa transacción. Se relee y se revoca eso.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<RevokeOutcome> RevokeReceiptAsync(PurchaseReceipt receipt, CancellationToken ct)
    {
        if (receipt.RefundedAtUtc is not null)
            return RevokeOutcome.AlreadyRevoked;

        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Marca condicionada: entre avisos simultáneos de la misma compra, solo uno retira lo otorgado.
        var marked = await db.PurchaseReceipts
            .Where(r => r.Id == receipt.Id && r.RefundedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.RefundedAtUtc, now), ct);
        if (marked == 0)
            return RevokeOutcome.AlreadyRevoked;

        // Sin usuario (cuenta borrada) solo queda el recibo marcado.
        if (receipt.UserId is { } userId && await db.Users.FindAsync([userId], ct) is { } user)
        {
            Retract(user, receipt, now);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return RevokeOutcome.Revoked;
    }

    /// <summary>Quita lo que la compra otorgó y el usuario todavía tiene (lo ya gastado no se cobra).</summary>
    private void Retract(User user, PurchaseReceipt receipt, DateTime now)
    {
        if (receipt.CoinsGranted > 0)
        {
            user.Coins = Math.Max(0, user.Coins - receipt.CoinsGranted);
            user.CoinsEarnedTotal = Math.Max(0, user.CoinsEarnedTotal - receipt.CoinsGranted);
        }

        if (receipt.LivesGranted > 0)
        {
            // Se materializa la regeneración pendiente y se quitan las vidas compradas que queden.
            var (maxLives, regen) = ProgressionLogic.LivesParams(user, _game, now);
            var (lives, anchor, _) = ProgressionLogic.ComputeLives(
                user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
            user.Lives = Math.Max(0, lives - receipt.LivesGranted);
            user.LivesUpdatedAtUtc = anchor;
        }

        // Premium: se descuentan los días otorgados de lo que falta por vencer, nunca hacia atrás.
        if (receipt.PremiumDaysGranted > 0 && user.PremiumUntilUtc is { } until && until > now)
        {
            var reduced = until.AddDays(-receipt.PremiumDaysGranted);
            user.PremiumUntilUtc = reduced > now ? reduced : now;
        }
    }

    public StoreProduct? FindProduct(string productId) =>
        _store.Products.FirstOrDefault(p => p.ProductId == productId);

    /// <summary>Canjea monedas ganadas jugando por una recarga completa de vidas.</summary>
    public async Task<ProfileDto> RefillWithCoinsAsync(long userId, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = DateTime.UtcNow;
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _game, now);
        var (lives, _, _) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);

        if (lives >= maxLives)
            throw new GameError(409, "lives_full", "Ya tienes las vidas completas.");
        if (user.Coins < _game.RefillCoinCost)
            throw new GameError(402, "not_enough_coins", $"Necesitas {_game.RefillCoinCost} monedas.");

        user.Coins -= _game.RefillCoinCost;
        user.Lives = maxLives;
        user.LivesUpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);

        return ProfileMapper.ToDto(user, _game, now);
    }
}

/// <summary>Qué hizo <see cref="StoreService.RevokeAsync"/>.</summary>
public enum RevokeOutcome
{
    /// <summary>Recibo marcado y lo otorgado retirado.</summary>
    Revoked,

    /// <summary>Ya estaba revocada (aviso repetido): no se hizo nada.</summary>
    AlreadyRevoked,

    /// <summary>La compra aún no se había canjeado: quedó registrada como anulada y ya no se podrá canjear.</summary>
    RecordedBeforeRedemption,

    /// <summary>No es una compra conocida (y no se pidió registrarla).</summary>
    Unknown
}
