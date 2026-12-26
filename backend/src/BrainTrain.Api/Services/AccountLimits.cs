using System.Threading.RateLimiting;

namespace BrainTrain.Api.Services;

/// <summary>
/// The limits of what a request turns out to do, which the rate limiter cannot know beforehand: accounts created from
/// an address in a day, and wrong passwords of an account. In memory: the game runs on one server, and a restart only
/// forgives.
/// </summary>
public sealed class AccountLimits(IConfiguration config) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _newAccounts =
        PerKey(config.GetValue("RateLimiting:NewAccountsPerDay", 200), TimeSpan.FromDays(1));

    private readonly PartitionedRateLimiter<string> _wrongPasswords = PerKey(10, TimeSpan.FromMinutes(15));

    /// <summary>To be called right before creating an account. 429 too_many_accounts if the address has no more left.</summary>
    public void CountNewAccount(string address)
    {
        using var lease = _newAccounts.AttemptAcquire(address);
        if (!lease.IsAcquired)
            throw new GameError(429, "too_many_accounts",
                "Hoy ya se han creado demasiadas cuentas desde esta conexión. Prueba con otra red o vuelve mañana.");
    }

    /// <summary>
    /// To be called before looking at a password. 429 rate_limited while the account waits, also with the right one:
    /// otherwise guessing would go on. A new password by email goes around it.
    /// </summary>
    public void RequirePasswordTry(string email)
    {
        using var lease = _wrongPasswords.AttemptAcquire(email, permitCount: 0);
        if (!lease.IsAcquired)
            throw new GameError(429, "rate_limited",
                "Demasiados intentos con esta cuenta. Espera unos minutos o recupera tu contraseña.");
    }

    /// <summary>It also counts for an email without an account, so that the wait does not tell which ones have it.</summary>
    public void CountWrongPassword(string email) => _wrongPasswords.AttemptAcquire(email).Dispose();

    public void Dispose()
    {
        _newAccounts.Dispose();
        _wrongPasswords.Dispose();
    }

    private static PartitionedRateLimiter<string> PerKey(int limit, TimeSpan window) =>
        PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(key,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 }));
}
