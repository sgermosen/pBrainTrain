using System.Net;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>
/// E1: la base de las pruebas de integración. Sin BT_TEST_POSTGRES corren sobre SQLite; con ella,
/// cada fábrica tiene su propia base PostgreSQL, creada al arrancar con MigrateAsync (las mismas
/// migraciones que producción) y borrada al desechar la fábrica.
/// </summary>
public class TestDatabaseTests
{
    [Fact]
    public async Task La_API_usa_la_base_propia_de_la_fabrica_con_el_proveedor_de_la_corrida()
    {
        using var factory = new ApiFactory();
        using var other = new ApiFactory();
        Assert.NotEqual(factory.Database.ConnectionString, other.Database.ConnectionString);

        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (TestDatabase.UsesPostgres)
        {
            Assert.Equal("postgres", factory.Database.Provider);
            Assert.True(db.Database.IsNpgsql());
            Assert.Equal(factory.Database.PostgresName, db.Database.GetDbConnection().Database);
        }
        else
        {
            Assert.Equal("sqlite", factory.Database.Provider);
            Assert.True(db.Database.IsSqlite());
            Assert.Equal(factory.Database.ConnectionString, db.Database.GetConnectionString());
        }
        // El seed corrió sobre esa base.
        Assert.True(await db.Questions.CountAsync() > 0);
        Assert.True(await db.Achievements.CountAsync() > 0);
    }

    [Fact]
    public async Task El_esquema_se_crea_como_en_produccion()
    {
        using var factory = new ApiFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (TestDatabase.UsesPostgres)
        {
            // MigrateAsync aplicó TODAS las migraciones, en orden, y el modelo no tiene cambios sin
            // su migración (si los tuviera, MigrateAsync ya habría fallado al arrancar la API).
            Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        }
        else
        {
            // SQLite (dev/pruebas): la API ya armó el esquema del modelo con EnsureCreated (por eso
            // otro EnsureCreated no crea nada), sin historial de migraciones.
            Assert.False(await db.Database.EnsureCreatedAsync());
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
        }
    }

    /// <summary>A model change without its migration shows up here too, without a PostgreSQL server.</summary>
    [Fact]
    public void Migrations_MatchTheModel()
    {
        using var db = new DesignTimeDbContextFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Al_desechar_la_fabrica_se_borra_su_base()
    {
        var factory = new ApiFactory();
        try
        {
            using (factory.CreateClient()) { } // arranca la API: crea la base y la siembra
            Assert.True(factory.Database.Exists());
        }
        finally
        {
            factory.Dispose();
        }
        Assert.False(factory.Database.Exists());
    }
}
