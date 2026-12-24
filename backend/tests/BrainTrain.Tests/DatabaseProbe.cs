using System.Data.Common;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrainTrain.Tests;

/// <summary>
/// Makes a race happen every time instead of once in a while: while armed, each request stops at the
/// gate until all the expected ones are there, so all of them have read the same rows before any of
/// them writes. Then it stays open, also for their retries.
/// </summary>
public sealed class RaceGate
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly Lock _lock = new();
    private TaskCompletionSource? _closed;
    private int _missing;

    public void Arm(int requests)
    {
        lock (_lock)
        {
            _missing = requests;
            _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public Task PassAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            if (_closed is not { } closed)
                return Task.CompletedTask;
            if (--_missing > 0)
                return closed.Task.WaitAsync(Patience, ct);
            _closed = null;
            closed.SetResult();
            return Task.CompletedTask;
        }
    }
}

/// <summary>What a test can do to the database calls of the API: force a race, make a save fail or slip in between two reads.</summary>
public sealed class DatabaseProbe
{
    /// <summary>Holds the requests that are about to save.</summary>
    public RaceGate SaveRace { get; } = new();

    /// <summary>Holds the requests that are about to open a transaction.</summary>
    public RaceGate TransactionRace { get; } = new();

    /// <summary>Runs before each save; if it throws, the save fails and nothing is written.</summary>
    public Func<AppDbContext, Task>? OnSaving { get; set; }

    /// <summary>Runs before each query, with its SQL.</summary>
    public Func<string, Task>? OnReading { get; set; }

    /// <summary>Runs when the rows of a query have been read and whoever asked for them does not have them yet, with its SQL.</summary>
    public Func<string, Task>? OnRead { get; set; }

    /// <summary>Runs before each ExecuteUpdate or ExecuteDelete, with its SQL.</summary>
    public Func<string, Task>? OnBulkWriting { get; set; }

    public static bool StoresAReceipt(AppDbContext db) =>
        db.ChangeTracker.Entries<PurchaseReceipt>().Any(e => e.State == EntityState.Added);

    /// <summary>Runs a request with a database that fails every time a purchase receipt is about to be stored.</summary>
    public async Task<HttpResponseMessage> WithFailingReceiptsAsync(Func<Task<HttpResponseMessage>> request)
    {
        OnSaving = db => StoresAReceipt(db)
            ? throw new DbUpdateException("The disk is full (simulated).", new IOException("No space left on device"))
            : Task.CompletedTask;
        try
        {
            return await request();
        }
        finally
        {
            OnSaving = null;
        }
    }

    public IInterceptor[] Interceptors => [new SaveInterceptor(this), new TransactionInterceptor(this), new CommandInterceptor(this)];

    private sealed class SaveInterceptor(DatabaseProbe probe) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (probe.OnSaving is { } hook)
                await hook((AppDbContext)eventData.Context!);
            await probe.SaveRace.PassAsync(cancellationToken);
            return result;
        }
    }

    private sealed class TransactionInterceptor(DatabaseProbe probe) : DbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            await probe.TransactionRace.PassAsync(cancellationToken);
            return result;
        }
    }

    private sealed class CommandInterceptor(DatabaseProbe probe) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (probe.OnReading is { } hook && command.CommandText.StartsWith("SELECT", StringComparison.Ordinal))
                await hook(command.CommandText);
            return result;
        }

        public override async ValueTask<InterceptionResult> DataReaderClosingAsync(
            DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
        {
            if (probe.OnRead is { } hook)
                await hook(command.CommandText);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (probe.OnBulkWriting is { } hook)
                await hook(command.CommandText);
            return result;
        }
    }
}
