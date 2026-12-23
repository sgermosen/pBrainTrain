using BrainTrain.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrainTrain.Infrastructure;

/// <summary>
/// Optimistic concurrency. An operation reads, decides and saves without locking anything; if another
/// request got in between, the save fails and the whole operation runs again from its first read. That
/// is what happens with an outdated <see cref="User.Version"/>, with a unique key that somebody else has
/// just taken and with a deadlock.
/// </summary>
public static class ConcurrencyRetry
{
    public const int MaxAttempts = 5;

    // Extended result codes of SQLite; the primary one (19) is every constraint, foreign keys included.
    private const int SqliteUnique = 2067;
    private const int SqlitePrimaryKey = 1555;

    /// <summary>
    /// The operation can run several times. It has to read everything it decides with, open its own
    /// transaction if it needs one, and leave out what cannot be repeated (asking a store, sending an email).
    /// Reading the player's row before anything else makes its version cover all the later reads too.
    /// </summary>
    public static async Task<T> RunAsync<T>(AppDbContext db, Func<Task<T>> operation, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Work that was pending before the operation would be lost if it runs again.");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception e) when (attempt < MaxAttempts && IsConflict(e))
            {
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(25 << (attempt - 1)), ct);
            }
        }
    }

    /// <summary>
    /// Searches the inner exceptions: EF Core wraps the errors of a save in DbUpdateException, and Npgsql
    /// wraps that one again in InvalidOperationException when the error is transient, as a deadlock is.
    /// </summary>
    public static bool IsConflict(Exception? error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            if (e is DbUpdateConcurrencyException
                or SqliteException { SqliteExtendedErrorCode: SqliteUnique or SqlitePrimaryKey }
                or PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation
                        or PostgresErrorCodes.DeadlockDetected
                        or PostgresErrorCodes.SerializationFailure
                })
                return true;
        }
        return false;
    }
}
