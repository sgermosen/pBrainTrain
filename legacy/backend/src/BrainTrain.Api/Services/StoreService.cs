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
    TestPlayers testPlayers,
    GameClock clock,
    IOptions<StoreOptions> storeOptions,
    IOptions<GameOptions> gameOptions)
{
    private readonly StoreOptions _store = storeOptions.Value;
    private readonly GameOptions _game = gameOptions.Value;

    public StoreCatalogDto Catalog() => new(
        _store.Products.Select(p => new StoreProductDto(p.ProductId, p.Name, p.Description, p.Lives, p.Coins, p.PriceHint)).ToList(),
        _game.RefillCoinCost);

    /// <summary>Largest receipt accepted (a StoreKit JWS is about 4 KB; a Play purchaseToken, 200 characters).</summary>
    internal const int MaxReceiptLength = 16 * 1024;

    /// <summary>
    /// Redeems a purchase of the app's store (C1/C2). What the receipt is depends on the platform:
    /// Google Play, TransactionId = orderId and Receipt = purchaseToken; App Store, TransactionId =
    /// StoreKit's transactionId and Receipt = its JWS or "" (the server asks Apple about the transaction).
    /// A transaction already redeemed or refunded → 409 duplicate_receipt. On that code the app closes the
    /// purchase and never sends it again, so no other failure may answer it.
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

        // Before asking the store, so that a retry of the app does not cost another query there.
        await ThrowIfRedeemedAsync(req.Platform, req.TransactionId, ct);

        var check = await verifier.VerifyAsync(req.Platform, req.ProductId, req.TransactionId, receipt, ct);
        if (!check.IsValid)
            throw new GameError(402, "invalid_receipt", "No se pudo verificar la compra.");

        var granted = await ConcurrencyRetry.RunAsync(db, async () =>
        {
            // And again: another request may have redeemed it meanwhile (the unique index brings us back here).
            await ThrowIfRedeemedAsync(req.Platform, req.TransactionId, ct);
            return await GrantAsync(userId, product, req.Platform, req.TransactionId, receipt, check.IsTest, ct);
        }, ct);

        if (check.ToAcknowledge)
            await verifier.AcknowledgeAsync(req.Platform, req.ProductId, req.TransactionId, receipt);
        return granted;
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
    /// Credits a verified product (store purchase or PayPal capture) and stores its receipt in the same
    /// save: the unique index on (platform, transaction) makes a second credit fail as a conflict.
    /// </summary>
    private async Task<PurchaseResponse> GrantAsync(
        long userId, StoreProduct product, StorePlatform platform, string transactionId, string receipt, bool isTest,
        CancellationToken ct)
    {
        if (isTest)
            testPlayers.Require(userId, "Es una compra de prueba: no se ha cobrado nada y no suma nada a esta cuenta.");

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = clock.UtcNow;

        // The lives regenerated so far count before adding the ones bought, which may go over the maximum.
        var (maxLives, regen) = ProgressionLogic.LivesParams(user, _game, now);
        var (lives, anchor, _) = ProgressionLogic.ComputeLives(
            user.Lives, user.LivesUpdatedAtUtc, now, maxLives, regen);
        user.Lives = lives + product.Lives;
        user.LivesUpdatedAtUtc = user.Lives >= maxLives ? now : anchor;
        RewardRules.AddCoins(user, product.Coins);

        // Premium starts now or when the current membership ends.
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
            PurchasedAtUtc = now,
            IsTest = isTest
        });
        await db.SaveChangesAsync(ct);

        return new PurchaseResponse(product.Lives, product.Coins, ToDto(user, now));
    }

    /// <summary>To be called before a charge: a session outlives, for up to an hour, the account it belongs to.</summary>
    public async Task RequirePlayerAsync(long userId, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
            throw new GameError(401, "user_not_found", "Usuario no encontrado.");
    }

    /// <summary>
    /// Credits a verified product at most ONCE per (platform, transaction): if this player already got it,
    /// answers what was granted then without adding it again (retries, lost answers, requests at the same
    /// time). A transaction redeemed by another account → 409 duplicate_receipt.
    /// </summary>
    public Task<PurchaseResponse> GrantOnceAsync(
        long userId, StoreProduct product, StorePlatform platform, string transactionId, string receipt, bool isTest,
        CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, async () =>
            await AlreadyGrantedAsync(userId, platform, transactionId, ct)
            ?? await GrantAsync(userId, product, platform, transactionId, receipt, isTest, ct), ct);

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
        return new PurchaseResponse(receipt.LivesGranted, receipt.CoinsGranted, ToDto(user, clock.UtcNow));
    }

    /// <summary>
    /// Revokes a refunded or voided purchase (C3): marks the receipt (RefundedAtUtc) and takes back what
    /// the player still has of it: coins and lives, never below 0, and the Premium days still ahead.
    /// Idempotent: a repeated notice, or several at once, take it back once. With
    /// <paramref name="recordIfUnknown"/>, a refund that arrives before the purchase is redeemed leaves the
    /// transaction stored as voided, so it can no longer be redeemed; if it is redeemed at that very moment,
    /// the unique index makes this run again and revoke it.
    /// </summary>
    public Task<RevokeOutcome> RevokeAsync(
        StorePlatform platform, string transactionId, string? productId, bool recordIfUnknown, CancellationToken ct) =>
        ConcurrencyRetry.RunAsync(db, async () =>
        {
            var receipt = await db.PurchaseReceipts.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Platform == platform && r.TransactionId == transactionId, ct);
            if (receipt is not null)
                return await RevokeReceiptAsync(receipt, ct);
            if (!recordIfUnknown)
                return RevokeOutcome.Unknown;

            var now = clock.UtcNow;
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
            await db.SaveChangesAsync(ct);
            return RevokeOutcome.RecordedBeforeRedemption;
        }, ct);

    private async Task<RevokeOutcome> RevokeReceiptAsync(PurchaseReceipt receipt, CancellationToken ct)
    {
        if (receipt.RefundedAtUtc is not null)
            return RevokeOutcome.AlreadyRevoked;

        var now = clock.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Conditional: of several notices of the same purchase at once, only one takes it back.
        var marked = await db.PurchaseReceipts
            .Where(r => r.Id == receipt.Id && r.RefundedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.RefundedAtUtc, now), ct);
        if (marked == 0)
            return RevokeOutcome.AlreadyRevoked;

        // Without a player (deleted account) only the marked receipt remains.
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

    /// <summary>A full refill of lives, paid with coins.</summary>
    public Task<ProfileDto> RefillWithCoinsAsync(long userId, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
    {
        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");

        var now = clock.UtcNow;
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

        return ToDto(user, now);
    }, ct);

    /// <summary>Buys an avatar with coins and puts it on right away.</summary>
    public Task<ProfileDto> BuyAvatarAsync(long userId, string code, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
    {
        if (AvatarCatalog.Find(code) is not { PriceCoins: > 0 } avatar)
            throw new GameError(400, "bad_avatar", "Ese avatar no está a la venta.");

        var user = await db.Users.FindAsync([userId], ct)
                   ?? throw new GameError(401, "user_not_found", "Usuario no encontrado.");
        if (AvatarCatalog.Owns(user, avatar.Code))
            throw new GameError(409, "already_owned", "Ya tienes ese avatar.");
        if (user.Coins < avatar.PriceCoins)
            throw new GameError(402, "not_enough_coins", $"Necesitas {avatar.PriceCoins} monedas.");

        user.Coins -= avatar.PriceCoins;
        user.OwnedAvatarsCsv = user.OwnedAvatarsCsv.Length == 0 ? avatar.Code : $"{user.OwnedAvatarsCsv},{avatar.Code}";
        user.AvatarCode = avatar.Code;
        await db.SaveChangesAsync(ct);

        return ToDto(user, clock.UtcNow);
    }, ct);

    private ProfileDto ToDto(User user, DateTime now) => ProfileMapper.ToDto(user, _game, now, clock.DayOf(now));
}

/// <summary>What <see cref="StoreService.RevokeAsync"/> did.</summary>
public enum RevokeOutcome
{
    /// <summary>Receipt marked, and what it granted taken back.</summary>
    Revoked,

    /// <summary>It was already revoked (repeated notice): nothing done.</summary>
    AlreadyRevoked,

    /// <summary>Not redeemed yet: stored as voided, so it can no longer be redeemed.</summary>
    RecordedBeforeRedemption,

    /// <summary>Not a known purchase, and storing it was not asked for.</summary>
    Unknown
}
