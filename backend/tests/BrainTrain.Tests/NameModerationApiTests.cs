using System.Net;
using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>A7: la moderación se aplica en todos los puntos de entrada y el admin puede buscar y resetear nombres.</summary>
public class NameModerationApiTests : IClassFixture<ApiFactory>
{
    private const string AdminKey = "test-admin-key-1234567890";
    private readonly ApiFactory _factory;

    public NameModerationApiTests(ApiFactory factory) => _factory = factory;

    private async Task SetDisplayNameInDbAsync(long userId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, name));
    }

    private HttpClient AdminClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);
        return client;
    }

    private static HttpRequestMessage Patch(string? displayName) => new(HttpMethod.Patch, "/api/v1/me")
    {
        Content = JsonContent.Create(new UpdateProfileRequest(displayName, null), options: TestClientExtensions.Json)
    };

    [Fact]
    public async Task Registro_ConNombreGrosero_Devuelve400NameNotAllowed()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostJson("/api/v1/auth/register",
            new RegisterRequest($"r{Guid.NewGuid():N}@test.com", "clave-segura-123", "P3nd3jo"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("name_not_allowed", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task Invitado_ConNombreDeContacto_Devuelve400_YSinNombreRecibeUnoNeutro()
    {
        var client = _factory.CreateClient();
        var bad = await client.PostJson("/api/v1/auth/guest",
            new GuestRequest($"device-{Guid.NewGuid():N}", "llamame 8095551234"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("name_not_allowed", (await bad.ReadProblemAsync()).Title);

        // Nombre vacío o solo con invisibles → nombre neutro, no error.
        var auth = await (await client.PostJson("/api/v1/auth/guest",
            new GuestRequest($"device-{Guid.NewGuid():N}", "​​"))).ReadAs<AuthResponse>();
        Assert.Matches(@"^Jugador\d{4}$", auth.Profile.DisplayName);
    }

    [Fact]
    public async Task EditarPerfil_ValidaLaModeracion_YGuardaElNombreLimpio()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();

        var bad = await client.SendAsync(Patch("www.mijuego.com"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("name_not_allowed", (await bad.ReadProblemAsync()).Title);

        var tooShort = await client.SendAsync(Patch(" a "));
        Assert.Equal("bad_name", (await tooShort.ReadProblemAsync()).Title);

        var ok = await (await client.SendAsync(Patch("  Penélope​   Cruz "))).ReadAs<ProfileDto>();
        Assert.Equal("Penélope Cruz", ok.DisplayName);
    }

    [Fact]
    public async Task Ascenso_ConNombreViejoNoPermitido_SeRechazaHastaCambiarlo()
    {
        var client = _factory.CreateClient();
        var guest = await client.NewGuestAsync();
        await SetDisplayNameInDbAsync(guest.Profile.Id, "Pendejo"); // nombre de antes de la moderación

        var email = $"up{Guid.NewGuid():N}@test.com";
        var rejected = await client.PostJson("/api/v1/auth/upgrade", new UpgradeRequest(email, "clave-segura-123"));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("name_not_allowed", (await rejected.ReadProblemAsync()).Title);

        await (await client.SendAsync(Patch("Explorador"))).ReadAs<ProfileDto>();
        var upgraded = await (await client.PostJson("/api/v1/auth/upgrade",
            new UpgradeRequest(email, "clave-segura-123"))).ReadAs<AuthResponse>();
        Assert.False(upgraded.Profile.IsGuest);
        Assert.Equal("Explorador", upgraded.Profile.DisplayName);
    }

    /// <summary>
    /// Sufijo único solo de letras: con dígitos hex al azar, 7+ dígitos (≈13 % de las veces) se
    /// leerían como un teléfono y el registro se rechazaría con razón.
    /// </summary>
    private static string LetterTag()
    {
        string tag;
        do tag = new string(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))).ToArray());
        while (!BrainTrain.Api.Services.NameModeration.IsAllowed($"Lupita {tag}"));
        return tag;
    }

    [Fact]
    public async Task Admin_BuscaUsuariosPorNombreEmailEId_Paginado()
    {
        var tag = LetterTag();
        var client = _factory.CreateClient();
        var email = $"busca{tag}@test.com";
        var reg = await (await client.PostJson("/api/v1/auth/register",
            new RegisterRequest(email, "clave-segura-123", $"Lupita {tag}"))).ReadAs<AuthResponse>();

        var admin = AdminClient();
        var byName = await (await admin.GetAsync($"/api/admin/users?search=LUPITA%20{tag}")).ReadAs<AdminUsersPageDto>();
        var found = Assert.Single(byName.Users);
        Assert.Equal(reg.Profile.Id, found.Id);
        Assert.Equal(email, found.Email);
        Assert.False(found.IsGuest);
        Assert.False(found.NameFlagged);
        Assert.Equal(1, byName.Total);
        Assert.Equal(0, byName.Page);
        Assert.Equal(20, byName.PageSize);

        var byEmail = await (await admin.GetAsync($"/api/admin/users?search=busca{tag}")).ReadAs<AdminUsersPageDto>();
        Assert.Equal(reg.Profile.Id, Assert.Single(byEmail.Users).Id);

        var byId = await (await admin.GetAsync($"/api/admin/users?search={reg.Profile.Id}")).ReadAs<AdminUsersPageDto>();
        Assert.Contains(byId.Users, u => u.Id == reg.Profile.Id);

        // Paginado: sin búsqueda lista a todos, 20 por página, del más nuevo al más viejo.
        for (var i = 0; i < 21; i++) await _factory.CreateClient().NewGuestAsync();
        var first = await (await admin.GetAsync("/api/admin/users")).ReadAs<AdminUsersPageDto>();
        var second = await (await admin.GetAsync("/api/admin/users?page=1")).ReadAs<AdminUsersPageDto>();
        Assert.Equal(20, first.Users.Count);
        Assert.True(first.Total >= 22);
        Assert.True(first.Users[0].Id > first.Users[^1].Id);
        Assert.True(first.Users[^1].Id > second.Users[0].Id);
    }

    [Fact]
    public async Task Admin_ReseteaUnNombreMarcado_AJugadorNumero()
    {
        var client = _factory.CreateClient();
        var guest = await client.NewGuestAsync();
        await SetDisplayNameInDbAsync(guest.Profile.Id, "xX Hitler Xx");

        var admin = AdminClient();
        var flagged = await (await admin.GetAsync($"/api/admin/users?search={guest.Profile.Id}")).ReadAs<AdminUsersPageDto>();
        Assert.True(flagged.Users.First(u => u.Id == guest.Profile.Id).NameFlagged);

        var reset = await (await admin.PostJson($"/api/admin/users/{guest.Profile.Id}/reset-name", new { }))
            .ReadAs<AdminUserDto>();
        Assert.Matches(@"^Jugador\d{4}$", reset.DisplayName);
        Assert.False(reset.NameFlagged);

        var me = await (await client.GetAsync("/api/v1/me")).ReadAs<ProfileDto>();
        Assert.Equal(reset.DisplayName, me.DisplayName);

        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostJson("/api/admin/users/999999999/reset-name", new { })).StatusCode);
    }

    [Fact]
    public async Task Admin_Usuarios_ExigenLaClave()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostJson("/api/admin/users/1/reset-name", new { })).StatusCode);
    }
}
