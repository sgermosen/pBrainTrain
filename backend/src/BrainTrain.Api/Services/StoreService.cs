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
            PurchasedAtUtc = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Carrera con el índice único (Platform, TransactionId): otro request canjeó primero.
            throw new GameError(409, "duplicate_receipt", "Esta compra ya fue canjeada.");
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
        if (receipt.UserId != userId)
            throw new GameError(409, "duplicate_receipt", "Esta compra ya fue canjeada por otra cuenta.");

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        return new PurchaseResponse(receipt.LivesGranted, receipt.CoinsGranted,
            ProfileMapper.ToDto(user, _game, DateTime.UtcNow));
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
