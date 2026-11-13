using System.Net;
using BrainTrain.Api;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>A6: recuperar la contraseña con un código de 6 dígitos enviado por correo.</summary>
public class PasswordResetTests : IClassFixture<ApiFactory>
{
    private const string Password = "clave-segura-123";
    private const string NewPassword = "otra-clave-456";
    private readonly ApiFactory _factory;

    public PasswordResetTests(ApiFactory factory) => _factory = factory;

    private async Task<(string Email, AuthResponse Auth)> RegisterAsync()
    {
        var email = $"rp{Guid.NewGuid():N}@test.com";
        var auth = await (await _factory.CreateClient().PostJson("/api/v1/auth/register",
            new RegisterRequest(email, Password, "Ana"))).ReadAs<AuthResponse>();
        return (email, auth);
    }

    private Task<HttpResponseMessage> ForgotAsync(string email) =>
        _factory.CreateClient().PostJson("/api/v1/auth/forgot-password", new ForgotPasswordRequest(email));

    private Task<HttpResponseMessage> ResetAsync(string email, string code, string newPassword = NewPassword) =>
        _factory.CreateClient().PostJson("/api/v1/auth/reset-password", new ResetPasswordRequest(email, code, newPassword));

    /// <summary>Pide el código y lo saca del correo número <paramref name="nth"/> que llega a esa dirección.</summary>
    private async Task<string> RequestCodeAsync(string email, int nth = 1)
    {
        var resp = await ForgotAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);
        return FakeEmailSender.CodeIn(await _factory.Emails.WaitForAsync(email, nth));
    }

    private static string WrongCode(string code) => code == "000000" ? "111111" : "000000";

    private async Task<HttpStatusCode> LoginStatusAsync(string email, string password) =>
        (await _factory.CreateClient().PostJson("/api/v1/auth/login", new LoginRequest(email, password))).StatusCode;

    private async Task<HttpStatusCode> RefreshStatusAsync(string refreshToken) =>
        (await _factory.CreateClient().PostJson("/api/v1/auth/refresh", new RefreshRequest(refreshToken))).StatusCode;

    /// <summary>"Viaja en el tiempo": los códigos de recuperación del usuario se crearon hace <paramref name="ago"/>.</summary>
    private async Task AgeResetCodesAsync(long userId, TimeSpan ago)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var at = DateTime.UtcNow - ago;
        await db.AuthCodes.Where(c => c.UserId == userId && c.Purpose == AuthCodePurpose.PasswordReset)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedAtUtc, at));
    }

    [Fact]
    public async Task ConElCodigoDelCorreo_CambiaLaContrasena_IniciaSesion_YCierraLasDemasSesiones()
    {
        var (email, auth) = await RegisterAsync();

        var code = await RequestCodeAsync(email);
        Assert.Matches(@"^\d{6}$", code);
        var mail = await _factory.Emails.WaitForAsync(email);
        Assert.Contains("contraseña", mail.Subject); // español por defecto
        Assert.Contains("15 minutos", mail.Body);

        var reset = await ResetAsync(email, code);
        var session = await reset.ReadAs<AuthResponse>();
        Assert.Equal(auth.Profile.Id, session.Profile.Id);
        Assert.False(string.IsNullOrEmpty(session.AccessToken));

        // Revoca TODOS los refresh tokens de antes; la sesión nueva sí sirve.
        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, await RefreshStatusAsync(session.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(email, Password));
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(email, NewPassword));
    }

    [Fact]
    public async Task CorreoDesconocido_Responde202_YNoEnviaNada()
    {
        var unknown = $"nadie{Guid.NewGuid():N}@test.com";
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(unknown)).StatusCode);

        // La cola es FIFO con un solo lector: si llegó el correo de después, el de antes también habría llegado.
        var (email, _) = await RegisterAsync();
        await RequestCodeAsync(email);
        Assert.DoesNotContain(_factory.Emails.Sent, m => m.To == unknown);
    }

    [Fact]
    public async Task CorreoMalFormado_Responde400BadEmail()
    {
        var resp = await ForgotAsync("no-es-un-correo");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("bad_email", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task CodigoIncorrecto_Responde400_YElQuintoFalloAgotaElCodigo()
    {
        var (email, _) = await RegisterAsync();
        var code = await RequestCodeAsync(email);

        for (var i = 1; i <= 4; i++)
        {
            var wrong = await ResetAsync(email, WrongCode(code));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
            Assert.Equal("invalid_code", (await wrong.ReadProblemAsync()).Title);
        }

        var fifth = await ResetAsync(email, WrongCode(code));
        Assert.Equal(HttpStatusCode.TooManyRequests, fifth.StatusCode);
        Assert.Equal("too_many_attempts", (await fifth.ReadProblemAsync()).Title);

        // Agotado: ni el código correcto sirve ya, y la contraseña no cambió.
        var right = await ResetAsync(email, code);
        Assert.Equal(HttpStatusCode.TooManyRequests, right.StatusCode);
        Assert.Equal("too_many_attempts", (await right.ReadProblemAsync()).Title);
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(email, Password));
    }

    [Fact]
    public async Task CodigoCorrectoAlQuintoIntento_TodaviaSirve()
    {
        var (email, _) = await RegisterAsync();
        var code = await RequestCodeAsync(email);
        for (var i = 1; i <= 4; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(email, WrongCode(code))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(email, code)).StatusCode);
    }

    [Fact]
    public async Task CodigoVencido_Responde400CodeExpired()
    {
        var (email, auth) = await RegisterAsync();
        var code = await RequestCodeAsync(email);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var past = DateTime.UtcNow.AddMinutes(-1);
            await db.AuthCodes.Where(c => c.UserId == auth.Profile.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAtUtc, past));
        }

        var resp = await ResetAsync(email, code);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("code_expired", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task ElCodigoEsDeUnSoloUso()
    {
        var (email, _) = await RegisterAsync();
        var code = await RequestCodeAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(email, code)).StatusCode);

        var again = await ResetAsync(email, code, "tercera-clave-789");
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal("invalid_code", (await again.ReadProblemAsync()).Title);
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(email, NewPassword));
    }

    [Fact]
    public async Task UnCodigoNuevo_ReemplazaAlAnterior()
    {
        var (email, auth) = await RegisterAsync();
        var first = await RequestCodeAsync(email);
        await AgeResetCodesAsync(auth.Profile.Id, TimeSpan.FromMinutes(2)); // pasó la espera de un minuto
        var second = await RequestCodeAsync(email, nth: 2);

        if (first != second) // (1 en un millón de que salga el mismo)
        {
            var old = await ResetAsync(email, first);
            Assert.Equal("invalid_code", (await old.ReadProblemAsync()).Title);
        }
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(email, second)).StatusCode);
    }

    [Fact]
    public async Task PedirloDosVecesSeguidas_NoReenvia_YElPrimerCodigoSigueSirviendo()
    {
        var (email, _) = await RegisterAsync();
        var code = await RequestCodeAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email)).StatusCode);

        var (other, _) = await RegisterAsync(); // vacía la cola: lo encolado antes ya se entregó
        await RequestCodeAsync(other);
        Assert.Single(_factory.Emails.Sent, m => m.To == email);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(email, code)).StatusCode);
    }

    [Fact]
    public async Task MasDeCincoPorHora_NoSeEnvianMas()
    {
        var (email, auth) = await RegisterAsync();
        for (var i = 1; i <= 5; i++)
        {
            await RequestCodeAsync(email, nth: i);
            await AgeResetCodesAsync(auth.Profile.Id, TimeSpan.FromMinutes(2));
        }

        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email)).StatusCode);
        var (other, _) = await RegisterAsync();
        await RequestCodeAsync(other);
        Assert.Equal(5, _factory.Emails.Sent.Count(m => m.To == email));
    }

    [Fact]
    public async Task ContrasenaNuevaDebil_Responde400WeakPassword()
    {
        var (email, _) = await RegisterAsync();
        var code = await RequestCodeAsync(email);
        var resp = await ResetAsync(email, code, "corta");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("weak_password", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task CorreoSinCuenta_AlRestablecer_Responde400InvalidCode()
    {
        var resp = await ResetAsync($"nadie{Guid.NewGuid():N}@test.com", "123456");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Equal("invalid_code", (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task ElCodigoSoloSeGuardaComoHash()
    {
        var (email, auth) = await RegisterAsync();
        var code = await RequestCodeAsync(email);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.AuthCodes.AsNoTracking().SingleAsync(c => c.UserId == auth.Profile.Id);
        Assert.Equal(AuthCodePurpose.PasswordReset, row.Purpose);
        Assert.DoesNotContain(code, row.CodeHash);
        Assert.Equal(44, row.CodeHash.Length); // HMAC-SHA256 en Base64
        Assert.InRange(row.ExpiresAtUtc - row.CreatedAtUtc, TimeSpan.FromMinutes(14.9), TimeSpan.FromMinutes(15.1));
    }

    [Fact]
    public async Task ConAcceptLanguage_ElCorreoSaleEnEseIdioma()
    {
        var (email, _) = await RegisterAsync();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "pt-BR,pt;q=0.9,en;q=0.8");
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostJson("/api/v1/auth/forgot-password", new ForgotPasswordRequest(email))).StatusCode);

        var mail = await _factory.Emails.WaitForAsync(email);
        Assert.Contains("senha", mail.Subject);
    }
}

/// <summary>A6: sin SMTP configurado, forgot-password responde 503 email_not_configured.</summary>
public class PasswordResetWithoutEmailTests : IClassFixture<NoEmailApiFactory>
{
    private readonly NoEmailApiFactory _factory;

    public PasswordResetWithoutEmailTests(NoEmailApiFactory factory) => _factory = factory;

    [Fact]
    public async Task SinSmtp_Responde503EmailNotConfigured()
    {
        var resp = await _factory.CreateClient().PostJson("/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("alguien@test.com"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        Assert.Equal("email_not_configured", (await resp.ReadProblemAsync()).Title);
    }

    [Theory]
    [InlineData("smtp.test.com", 587, "no-reply@test.com", true)]
    [InlineData("smtp.test.com", 587, "BrainTrain <no-reply@test.com>", true)]
    [InlineData("", 587, "no-reply@test.com", false)]
    [InlineData("smtp.test.com", 587, "", false)]
    [InlineData("smtp.test.com", 587, "no es un correo", false)]
    [InlineData("smtp.test.com", 0, "no-reply@test.com", false)]
    public void SmtpConfigurado_ExigeHostPuertoYRemitenteValido(string host, int port, string from, bool expected) =>
        Assert.Equal(expected, new SmtpOptions { Host = host, Port = port, From = from }.IsConfigured);
}
