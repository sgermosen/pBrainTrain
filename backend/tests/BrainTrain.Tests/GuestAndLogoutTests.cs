using System.Net;
using System.Net.Http.Headers;
using BrainTrain.Api;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>A4: el ascenso suelta el DeviceId, "invitado" solo recupera invitados y POST /auth/logout.</summary>
public class GuestAndLogoutTests : IClassFixture<ApiFactory>
{
    private const string Password = "clave-segura-123";
    private readonly ApiFactory _factory;

    public GuestAndLogoutTests(ApiFactory factory) => _factory = factory;

    private async Task<AuthResponse> RegisterAsync(HttpClient client, string email) =>
        await (await client.PostJson("/api/v1/auth/register", new RegisterRequest(email, Password, "Ana"))).ReadAs<AuthResponse>();

    private async Task<AuthResponse> LoginAsync(string email) =>
        await (await _factory.CreateClient().PostJson("/api/v1/auth/login", new LoginRequest(email, Password))).ReadAs<AuthResponse>();

    private async Task<HttpStatusCode> RefreshStatusAsync(string refreshToken) =>
        (await _factory.CreateClient().PostJson("/api/v1/auth/refresh", new RefreshRequest(refreshToken))).StatusCode;

    private HttpClient ClientWith(AuthResponse auth)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    [Fact]
    public async Task Ascenso_SueltaElDispositivo_YJugarComoInvitadoCreaUnoNuevo()
    {
        var device = $"device-{Guid.NewGuid():N}";
        var client = _factory.CreateClient();
        var guest = await (await client.PostJson("/api/v1/auth/guest", new GuestRequest(device, "Pequeña"))).ReadAs<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", guest.AccessToken);

        var email = $"up{Guid.NewGuid():N}@test.com";
        await (await client.PostJson("/api/v1/auth/upgrade", new UpgradeRequest(email, Password))).ReadAs<AuthResponse>();

        // Mismo teléfono, "Jugar como invitado": cuenta NUEVA, no la registrada sin contraseña.
        var again = await (await _factory.CreateClient().PostJson("/api/v1/auth/guest",
            new GuestRequest(device, null))).ReadAs<AuthResponse>();
        Assert.NotEqual(guest.Profile.Id, again.Profile.Id);
        Assert.True(again.Profile.IsGuest);
        Assert.Null(again.Profile.Email);

        // La cuenta ascendida sigue entrando con su contraseña.
        Assert.Equal(guest.Profile.Id, (await LoginAsync(email)).Profile.Id);
    }

    [Fact]
    public async Task Invitado_NoDevuelveUnaCuentaRegistradaQueRetuvoElDispositivo()
    {
        var device = $"device-{Guid.NewGuid():N}";
        var registered = await RegisterAsync(_factory.CreateClient(), $"r{Guid.NewGuid():N}@test.com");
        using (var scope = _factory.Services.CreateScope())
        {
            // Datos de antes de la corrección: una cuenta con email que conservó su DeviceId.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Users.Where(u => u.Id == registered.Profile.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeviceId, device));
        }

        var guest = await (await _factory.CreateClient().PostJson("/api/v1/auth/guest",
            new GuestRequest(device, null))).ReadAs<AuthResponse>();
        Assert.NotEqual(registered.Profile.Id, guest.Profile.Id);
        Assert.True(guest.Profile.IsGuest);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var old = await db.Users.AsNoTracking().FirstAsync(u => u.Id == registered.Profile.Id);
            Assert.Null(old.DeviceId);
        }
    }

    [Fact]
    public async Task Logout_RevocaSoloEseRefreshToken()
    {
        var email = $"l{Guid.NewGuid():N}@test.com";
        await RegisterAsync(_factory.CreateClient(), email);
        var phone = await LoginAsync(email);
        var tablet = await LoginAsync(email);

        var resp = await ClientWith(phone).PostJson("/api/v1/auth/logout", new LogoutRequest(phone.RefreshToken, false));
        Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(phone.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, await RefreshStatusAsync(tablet.RefreshToken));

        // Repetirlo no falla (idempotente).
        Assert.Equal(HttpStatusCode.NoContent,
            (await ClientWith(phone).PostJson("/api/v1/auth/logout", new LogoutRequest(phone.RefreshToken, false))).StatusCode);
    }

    [Fact]
    public async Task Logout_EnTodosLosDispositivos_RevocaTodos()
    {
        var email = $"l{Guid.NewGuid():N}@test.com";
        var reg = await RegisterAsync(_factory.CreateClient(), email);
        var phone = await LoginAsync(email);
        var tablet = await LoginAsync(email);

        var resp = await ClientWith(reg).PostJson("/api/v1/auth/logout", new LogoutRequest("", true));
        Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(reg.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(phone.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(tablet.RefreshToken));

        // Cerrar sesión no bloquea la cuenta: vuelve a entrar con su contraseña.
        Assert.Equal(reg.Profile.Id, (await LoginAsync(email)).Profile.Id);
    }

    [Fact]
    public async Task Logout_ConElRefreshTokenDeOtro_NoLoRevoca()
    {
        var mine = await _factory.CreateClient().NewGuestAsync();
        var theirs = await _factory.CreateClient().NewGuestAsync();

        var resp = await ClientWith(mine).PostJson("/api/v1/auth/logout", new LogoutRequest(theirs.RefreshToken, false));
        Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await RefreshStatusAsync(theirs.RefreshToken));
    }

    [Fact]
    public async Task Logout_SinSesion_Devuelve401()
    {
        var resp = await _factory.CreateClient().PostJson("/api/v1/auth/logout", new LogoutRequest("x", false));
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
