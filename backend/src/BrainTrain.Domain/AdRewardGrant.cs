namespace BrainTrain.Domain;

/// <summary>
/// Recompensa de un anuncio confirmada por AdMob con verificación del lado del servidor (SSV):
/// AdMob avisa, con su firma, que el usuario terminó de ver el anuncio recompensado. Con
/// Ads:RequireSsv activo, POST /api/v1/ads/reward-life consume una pendiente
/// (ConsumedAtUtc = null) en vez de creerle a la app. El TransactionId de AdMob es único: un
/// aviso repetido no da otra recompensa.
/// </summary>
public class AdRewardGrant
{
    public long Id { get; set; }

    /// <summary>transaction_id del aviso SSV de AdMob.</summary>
    public string TransactionId { get; set; } = string.Empty;

    public long UserId { get; set; }
    public User? User { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Cuándo se canjeó por una vida; null = pendiente.</summary>
    public DateTime? ConsumedAtUtc { get; set; }
}
