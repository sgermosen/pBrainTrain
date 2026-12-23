using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrainTrain.Tests;

/// <summary>The rules of the retry and of the version of a player's row. ParallelRequestTests has the races of whole requests.</summary>
public class ConcurrencyRetryTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ConcurrencyRetryTests(ApiFactory factory) => _factory = factory;

    private static DbUpdateException FailedSave(Exception cause) => new("An error occurred while saving.", cause);

    private static PostgresException Postgres(string sqlState) => new("error", "ERROR", "ERROR", sqlState);

    private static SqliteException Sqlite(int extendedCode) => new("constraint failed", 19, extendedCode);

    [Fact]
    public void Conflicts_AreRecognized_HoweverDeepTheyAreWrapped()
    {
        Exception[] conflicts =
        [
            new DbUpdateConcurrencyException("The version is older."),
            Sqlite(2067), // unique; without a wrapper, as ExecuteUpdate throws it
            FailedSave(Sqlite(1555)), // primary key
            FailedSave(Postgres(PostgresErrorCodes.UniqueViolation)),
            FailedSave(Postgres(PostgresErrorCodes.SerializationFailure)),
            // Npgsql reports the errors it considers transient inside one more exception.
            new InvalidOperationException("Likely due to a transient failure.", FailedSave(Postgres(PostgresErrorCodes.DeadlockDetected)))
        ];
        Assert.All(conflicts, e => Assert.True(ConcurrencyRetry.IsConflict(e), e.ToString()));
    }

    [Fact]
    public void OtherErrors_AreNotConflicts()
    {
        Exception?[] others =
        [
            null,
            FailedSave(Sqlite(787)), // foreign key
            FailedSave(Postgres(PostgresErrorCodes.ForeignKeyViolation)),
            new InvalidOperationException("Likely due to a transient failure.", FailedSave(new TimeoutException())),
            new GameError(409, "no_lives", "Sin vidas.")
        ];
        Assert.All(others, e => Assert.False(ConcurrencyRetry.IsConflict(e), e?.ToString()));
    }

    [Fact]
    public async Task AConflict_RunsTheOperationAgain_WithACleanContext()
    {
        var runs = 0;
        var result = await _factory.WithDbAsync(db => ConcurrencyRetry.RunAsync(db, () =>
        {
            Assert.Empty(db.ChangeTracker.Entries());
            db.Users.Add(new User());
            return ++runs < 3 ? throw new DbUpdateConcurrencyException() : Task.FromResult("done");
        }, default));

        Assert.Equal(("done", 3), (result, runs));
    }

    [Fact]
    public async Task AfterFiveTries_TheConflictGoesUp()
    {
        var runs = 0;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _factory.WithDbAsync(db =>
            ConcurrencyRetry.RunAsync<int>(db, () =>
            {
                runs++;
                throw new DbUpdateConcurrencyException();
            }, default)));

        Assert.Equal(5, runs);
    }

    [Fact]
    public async Task AnyOtherError_GoesUpAtOnce()
    {
        var runs = 0;
        await Assert.ThrowsAsync<DbUpdateException>(() => _factory.WithDbAsync(db =>
            ConcurrencyRetry.RunAsync<int>(db, () =>
            {
                runs++;
                throw FailedSave(new IOException("No space left on device"));
            }, default)));

        Assert.Equal(1, runs);
    }

    /// <summary>A second run would silently drop it.</summary>
    [Fact]
    public async Task WorkPendingFromBefore_IsRejected()
    {
        await _factory.WithDbAsync(async db =>
        {
            await using (await db.Database.BeginTransactionAsync())
                await Assert.ThrowsAsync<InvalidOperationException>(() => ConcurrencyRetry.RunAsync(db, () => Task.FromResult(1), default));

            db.Users.Add(new User());
            return await Assert.ThrowsAsync<InvalidOperationException>(() => ConcurrencyRetry.RunAsync(db, () => Task.FromResult(1), default));
        });
    }

    [Fact]
    public async Task EachSaveAddsOneToTheVersion_AndASaveOverANewerOneFails()
    {
        var userId = (await _factory.CreateClient().NewGuestAsync()).Profile.Id;
        await _factory.WithDbAsync(async late =>
        {
            var old = await late.Users.SingleAsync(u => u.Id == userId);
            await _factory.WithDbAsync(async db =>
            {
                var user = await db.Users.SingleAsync(u => u.Id == userId);
                user.Coins += 5;
                await db.SaveChangesAsync();
                user.Coins += 5;
                return await db.SaveChangesAsync();
            });
            old.Coins += 1;
            return await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => late.SaveChangesAsync());
        });

        var row = await _factory.UserRowAsync(userId);
        Assert.Equal((10, 2), (row.Coins, row.Version));
    }
}
