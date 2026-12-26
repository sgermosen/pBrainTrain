namespace BrainTrain.Domain;

public class Achievement
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Emoji { get; set; } = "🏆";
    public AchievementTier Tier { get; set; }
    public int XpReward { get; set; }
    public int CoinReward { get; set; }
    public AchievementCriteria CriteriaType { get; set; }
    public int Threshold { get; set; }

    /// <summary>Solo para criterios por categoría (maestría).</summary>
    public int? CategoryId { get; set; }
}

public class UserAchievement
{
    public long UserId { get; set; }
    public User? User { get; set; }
    public int AchievementId { get; set; }
    public Achievement? Achievement { get; set; }
    public DateTime UnlockedAtUtc { get; set; }
}

/// <summary>
/// Recibo de compra validado. TransactionId único evita re-canjear el mismo
/// recibo (replay). El recibo crudo no se almacena, solo su hash.
/// </summary>
public class PurchaseReceipt
{
    public long Id { get; set; }

    /// <summary>
    /// Null si el comprador borró su cuenta: el recibo se conserva anonimizado (sin datos
    /// personales) para que esa transacción no se pueda volver a canjear en otra cuenta y para
    /// la contabilidad de las ventas.
    /// </summary>
    public long? UserId { get; set; }
    public User? User { get; set; }
    public StorePlatform Platform { get; set; }
    public string ProductId { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
    public string ReceiptHash { get; set; } = string.Empty;
    public int LivesGranted { get; set; }
    public int CoinsGranted { get; set; }

    /// <summary>Días de Premium que otorgó (para retirarlos si la compra se reembolsa).</summary>
    public int PremiumDaysGranted { get; set; }

    public DateTime PurchasedAtUtc { get; set; }

    /// <summary>Paid with play money: a sandbox, a license tester of Google Play or a test receipt. It is not a sale.</summary>
    public bool IsTest { get; set; }

    /// <summary>
    /// Cuándo la tienda avisó que la compra se reembolsó o se anuló; lo otorgado ya se retiró
    /// (solo una vez: revocar es idempotente). Un recibo sin usuario, sin nada otorgado y con
    /// esta fecha es un reembolso que llegó antes del canje: así esa transacción ya no se puede
    /// canjear después.
    /// </summary>
    public DateTime? RefundedAtUtc { get; set; }
}
