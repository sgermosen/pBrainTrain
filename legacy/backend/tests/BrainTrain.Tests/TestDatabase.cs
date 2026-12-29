using Microsoft.Data.Sqlite;
using Npgsql;

namespace BrainTrain.Tests;

/// <summary>
/// La base temporal de una fábrica de pruebas (<see cref="ApiFactory"/>), única por fábrica: un
/// archivo SQLite en la carpeta temporal o, si existe la variable <see cref="PostgresVariable"/>,
/// una base PostgreSQL de nombre único en ese servidor. La crea la API al arrancar, como en
/// producción: SQLite con EnsureCreated y PostgreSQL con MigrateAsync (así las pruebas ejercitan
/// las migraciones). <see cref="Drop"/> la borra al terminar.
/// </summary>
public sealed class TestDatabase
{
    /// <summary>
    /// Variable de entorno con la cadena base de PostgreSQL, sin base de datos (p. ej.
    /// <c>Host=localhost;Port=5432;Username=postgres;Password=postgres</c>). Sin ella: SQLite.
    /// Si la cadena trae Database, esa es la base de mantenimiento desde la que se crean y borran
    /// las de prueba (por defecto, "postgres").
    /// </summary>
    public const string PostgresVariable = "BT_TEST_POSTGRES";

    /// <summary>Prefijo de las bases PostgreSQL de prueba (nombre completo: prefijo + GUID).</summary>
    public const string PostgresPrefix = "bt_test_";

    private static readonly string? PostgresBase =
        Environment.GetEnvironmentVariable(PostgresVariable) is { } value && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    /// <summary>true si esta corrida de pruebas usa PostgreSQL (existe <see cref="PostgresVariable"/>).</summary>
    public static bool UsesPostgres => PostgresBase is not null;

    private readonly string? _sqlitePath;
    private readonly string? _postgresName;
    private int _dropped;

    public TestDatabase()
    {
        if (PostgresBase is not null)
        {
            _postgresName = $"{PostgresPrefix}{Guid.NewGuid():N}";
            ConnectionString = new NpgsqlConnectionStringBuilder(PostgresBase) { Database = _postgresName }.ConnectionString;
        }
        else
        {
            _sqlitePath = Path.Combine(Path.GetTempPath(), $"braintrain-test-{Guid.NewGuid():N}.db");
            ConnectionString = $"Data Source={_sqlitePath}";
        }
    }

    /// <summary>"postgres" o "sqlite": el valor de Database:Provider de la API.</summary>
    public string Provider => _postgresName is not null ? "postgres" : "sqlite";

    /// <summary>Cadena de conexión a la base de esta fábrica.</summary>
    public string ConnectionString { get; }

    /// <summary>Nombre de la base PostgreSQL (null con SQLite).</summary>
    public string? PostgresName => _postgresName;

    /// <summary>La configuración que hace que la API use esta base.</summary>
    public Dictionary<string, string?> Settings => _postgresName is not null
        ? new() { ["Database:Provider"] = Provider, ["ConnectionStrings:Postgres"] = ConnectionString }
        : new() { ["Database:Provider"] = Provider, ["ConnectionStrings:Sqlite"] = ConnectionString };

    /// <summary>¿Existe todavía la base? (SQLite: el archivo; PostgreSQL: la base en el servidor).</summary>
    public bool Exists()
    {
        if (_postgresName is null)
            return File.Exists(_sqlitePath);
        using var admin = new NpgsqlConnection(MaintenanceConnectionString());
        admin.Open();
        using var cmd = admin.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM pg_database WHERE datname = @name";
        cmd.Parameters.AddWithValue("name", _postgresName);
        return cmd.ExecuteScalar() is not null;
    }

    /// <summary>
    /// Borra la base (solo la primera vez). Lo hace con lo mejor posible: un fallo aquí no tumba
    /// la corrida, a lo sumo deja una base de prueba (las de PostgreSQL se reconocen por el prefijo).
    /// </summary>
    public void Drop()
    {
        if (Interlocked.Exchange(ref _dropped, 1) == 1)
            return;
        try
        {
            if (_postgresName is not null)
                DropPostgres(_postgresName);
            else
                DropSqlite();
        }
        catch
        {
            // best effort
        }
    }

    private void DropSqlite()
    {
        // El pool de Microsoft.Data.Sqlite deja el archivo abierto y en Windows no se puede
        // borrar: sin esto cada corrida dejaba sus bases de prueba en %TEMP%.
        SqliteConnection.ClearPool(new SqliteConnection(ConnectionString));
        File.Delete(_sqlitePath!);
    }

    private void DropPostgres(string name)
    {
        // Primero se cierran las conexiones que el pool de Npgsql guarda abiertas hacia esta base;
        // WITH (FORCE) (PostgreSQL 13+) corta cualquier otra que siga viva.
        using (var conn = new NpgsqlConnection(ConnectionString))
            NpgsqlConnection.ClearPool(conn);

        using var admin = new NpgsqlConnection(MaintenanceConnectionString());
        admin.Open();
        using var cmd = admin.CreateCommand();
        cmd.CommandText = $"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)";
        cmd.ExecuteNonQuery();
    }

    /// <summary>Conexión (sin pool) a la base de mantenimiento del servidor de <see cref="PostgresVariable"/>.</summary>
    public static string MaintenanceConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder(PostgresBase
            ?? throw new InvalidOperationException($"{PostgresVariable} no está definida")) { Pooling = false };
        if (string.IsNullOrWhiteSpace(builder.Database))
            builder.Database = "postgres";
        return builder.ConnectionString;
    }
}
