using BrainTrain.Api;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>
/// Las fechas se guardan truncadas a microsegundos (la precisión de PostgreSQL) y la entidad en
/// memoria queda igual que la base: lo que la API devuelve justo después de guardar coincide con lo
/// que devuelve al releer. Antes, en PostgreSQL, el PremiumUntilUtc de una compra y el de su
/// reintento idempotente diferían en décimas de microsegundo.
/// </summary>
public class TimestampPrecisionTests : IClassFixture<ApiFactory>
{
    private static readonly DateTime Second = new(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    /// <summary>…05.1234567 (décimas de microsegundo que PostgreSQL no guarda).</summary>
    private static readonly DateTime Precise = Second.AddTicks(1_234_567);

    /// <summary>…05.123456: lo que queda al truncar a microsegundos.</summary>
    private static readonly DateTime Truncated = Second.AddTicks(1_234_560);

    private readonly ApiFactory _factory;

    public TimestampPrecisionTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Una_fecha_modificada_queda_en_microsegundos_en_memoria_en_la_base_y_en_la_API()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == auth.Profile.Id);
            user.PremiumUntilUtc = Precise;
            await db.SaveChangesAsync();

            Assert.Equal(Truncated, user.PremiumUntilUtc);
            Assert.Equal(DateTimeKind.Utc, user.PremiumUntilUtc!.Value.Kind);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(Truncated, await db.Users.AsNoTracking()
                .Where(u => u.Id == auth.Profile.Id).Select(u => u.PremiumUntilUtc).SingleAsync());
        }

        var me = await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        Assert.Equal(Truncated, me.PremiumUntilUtc);
    }

    [Fact]
    public async Task Una_entidad_nueva_se_guarda_con_sus_fechas_en_microsegundos()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();

        long codeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var code = new AuthCode
            {
                UserId = auth.Profile.Id, Purpose = AuthCodePurpose.PortalLogin, CodeHash = "prueba-precision",
                CreatedAtUtc = Precise, ExpiresAtUtc = Precise.AddMinutes(10), UsedAtUtc = Precise
            };
            db.AuthCodes.Add(code);
            await db.SaveChangesAsync(); // SaveChanges sin cancelación: también pasa por el truncado
            codeId = code.Id;

            Assert.Equal(Truncated, code.CreatedAtUtc);
            Assert.Equal(Truncated.AddMinutes(10), code.ExpiresAtUtc);
            Assert.Equal(Truncated, code.UsedAtUtc);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.AuthCodes.AsNoTracking().SingleAsync(c => c.Id == codeId);
            Assert.Equal(Truncated, stored.CreatedAtUtc);
            Assert.Equal(Truncated.AddMinutes(10), stored.ExpiresAtUtc);
            Assert.Equal(Truncated, stored.UsedAtUtc);
        }
    }

    [Fact]
    public void SaveChanges_sincrono_tambien_trunca_y_solo_toca_las_fechas_que_cambiaron()
    {
        long userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new User
            {
                DisplayName = "Precision", IsGuest = true, DeviceId = $"device-{Guid.NewGuid():N}",
                CreatedAtUtc = Precise, LivesUpdatedAtUtc = Precise, WeekStartUtc = DateOnly.FromDateTime(Second)
            };
            db.Users.Add(user);
            db.SaveChanges();
            Assert.Equal(Truncated, user.CreatedAtUtc);
            Assert.Equal(Truncated, user.LivesUpdatedAtUtc);
            userId = user.Id;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Una fecha sin truncar que nadie cambió (p. ej. leída de una base SQLite vieja) no se toca
            // ni se marca como modificada: solo se trunca la que cambió.
            var user = db.Users.AsNoTracking().Single(u => u.Id == userId);
            user.CreatedAtUtc = Precise;
            db.Users.Attach(user);
            user.LivesUpdatedAtUtc = Precise.AddSeconds(1);
            db.SaveChanges();
            Assert.Equal(Truncated.AddSeconds(1), user.LivesUpdatedAtUtc);
            Assert.Equal(Precise, user.CreatedAtUtc);
        }
    }
}
