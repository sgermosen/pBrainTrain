using System.Net;
using System.Net.Http.Headers;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>B2: código de la app para entrar al portal web (también invitados).</summary>
public class PortalCodeTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PortalCodeTests(ApiFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, AuthResponse Auth)> GuestAsync()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();
        return (client, auth);
    }

    private static async Task<PortalCodeResponse> NewCodeAsync(HttpClient client) =>
        await (await client.PostAsync("/api/v1/auth/portal-code", null)).ReadAs<PortalCodeResponse>();

    private Task<HttpResponseMessage> PortalLoginAsync(string code) =>
        _factory.CreateClient().PostJson("/api/v1/auth/portal-login", new PortalLoginRequest(code));

    private static async Task AssertInvalidCodeAsync(HttpResponseMessage resp)
    {
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("invalid_code", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task ElCodigo_Tiene8CaracteresDelAlfabetoDeDuelos_YVale10Minutos()
    {
        var (client, _) = await GuestAsync();
        var code = await NewCodeAsync(client);
        Assert.Matches("^[" + DuelService.CodeAlphabet + "]{8}$", code.Code);
        Assert.Equal(600, code.ExpiresInSeconds);
    }

    [Fact]
    public async Task ConElCodigo_EntraComoElMismoJugador_YEsDeUnSoloUso()
    {
        var (client, guest) = await GuestAsync();
        var code = await NewCodeAsync(client);

        var session = await (await PortalLoginAsync(code.Code)).ReadAs<AuthResponse>();
        Assert.Equal(guest.Profile.Id, session.Profile.Id);
        Assert.True(session.Profile.IsGuest);

        // La sesión del portal sirve para la API (p. ej. el perfil).
        var portal = _factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        Assert.Equal(guest.Profile.Id, (await (await portal.GetAsync("/api/v1/me")).ReadAs<ProfileDto>()).Id);

        await AssertInvalidCodeAsync(await PortalLoginAsync(code.Code));
    }

    [Fact]
    public async Task AceptaMinusculasEspaciosYGuiones()
    {
        var (client, guest) = await GuestAsync();
        var code = (await NewCodeAsync(client)).Code;
        var typed = $" {code[..4].ToLowerInvariant()}-{code[4..].ToLowerInvariant()} ";

        var session = await (await PortalLoginAsync(typed)).ReadAs<AuthResponse>();
        Assert.Equal(guest.Profile.Id, session.Profile.Id);
    }

    [Fact]
    public async Task UnCodigoNuevo_InvalidaElAnterior()
    {
        var (client, guest) = await GuestAsync();
        var first = await NewCodeAsync(client);
        var second = await NewCodeAsync(client);

        await AssertInvalidCodeAsync(await PortalLoginAsync(first.Code));
        Assert.Equal(guest.Profile.Id, (await (await PortalLoginAsync(second.Code)).ReadAs<AuthResponse>()).Profile.Id);
    }

    [Fact]
    public async Task CodigoVencido_Responde400InvalidCode()
    {
        var (client, guest) = await GuestAsync();
        var code = await NewCodeAsync(client);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var past = DateTime.UtcNow.AddSeconds(-1);
            await db.AuthCodes.Where(c => c.UserId == guest.Profile.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAtUtc, past));
        }

        await AssertInvalidCodeAsync(await PortalLoginAsync(code.Code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABC")]
    [InlineData("ABCDEFGHJK")]
    [InlineData("IIIIOOOO")] // fuera del alfabeto
    [InlineData("ZZZZ2222")] // con forma de código, pero nadie lo generó
    public async Task CodigoInventadoOMalFormado_Responde400InvalidCode(string code) =>
        await AssertInvalidCodeAsync(await PortalLoginAsync(code));

    [Fact]
    public async Task PedirCodigo_SinSesion_Responde401()
    {
        var resp = await _factory.CreateClient().PostAsync("/api/v1/auth/portal-code", null);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task DosCanjesALaVez_SoloUnoEntra()
    {
        var (client, _) = await GuestAsync();
        var code = await NewCodeAsync(client);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PortalLoginAsync(code.Code)));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Fact]
    public async Task ElCodigoSoloSeGuardaComoHash()
    {
        var (client, guest) = await GuestAsync();
        var code = await NewCodeAsync(client);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.AuthCodes.AsNoTracking().SingleAsync(c => c.UserId == guest.Profile.Id && c.UsedAtUtc == null);
        Assert.Equal(AuthCodePurpose.PortalLogin, row.Purpose);
        Assert.DoesNotContain(code.Code, row.CodeHash);
        Assert.Equal(44, row.CodeHash.Length);
    }

    [Fact]
    public async Task ElPortal_OfreceEntrarConCodigoDeLaApp()
    {
        var html = await _factory.CreateClient().GetStringAsync("/portal/index.html");
        Assert.Contains("Entrar con código de la app", html);
        Assert.Contains("/api/v1/auth/portal-login", html);
    }

    [Theory]
    [InlineData("abcd-efgh", "ABCDEFGH")]
    [InlineData(" ABCD EFGH ", "ABCDEFGH")]
    [InlineData("ABCDEFG", null)]
    [InlineData("ABCDEFG1", null)] // el 1 no está en el alfabeto
    [InlineData(null, null)]
    public void NormalizaElCodigoTecleado(string? typed, string? expected) =>
        Assert.Equal(expected, AuthService.NormalizePortalCode(typed));
}
