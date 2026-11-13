using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.App.Core.Tests;

/// <summary>
/// La cuenta en la app (D1) contra el backend real: cerrar sesión (A4), recuperar la contraseña (A6),
/// borrar la cuenta (B1), comprar en la web con el código del portal (B2) y nombres moderados (A7).
/// </summary>
public class AccountE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private const string Password = "clave-muy-segura-1";
    private const string NewPassword = "otra-clave-segura-2";

    private static string NewEmail() => $"cuenta{Guid.NewGuid():N}@test.com";

    private sealed record Phone(ApiClient Api, ITokenStore Tokens, FakeNav Nav, FakeDevice Device, InMemoryPreferences Prefs);

    /// <summary>Un teléfono que entra como invitado con «¡Jugar ya!».</summary>
    private async Task<Phone> GuestAsync(string name)
    {
        var api = backend.NewApiClient(out var tokens);
        var phone = new Phone(api, tokens, new FakeNav(), new FakeDevice(), new InMemoryPreferences());
        await new OnboardingViewModel(api, phone.Device, phone.Nav) { DisplayName = name }.PlayAsGuestCommand.ExecuteAsync(null);
        Assert.Contains("//home", phone.Nav.Routes);
        return phone;
    }

    private static SettingsViewModel Settings(Phone phone, AppLinks? links = null, ILinkOpener? opener = null) =>
        new(phone.Api, new FakeReminders(), phone.Prefs, phone.Nav,
            new AccountSession(phone.Api, phone.Prefs, phone.Device), links, opener);

    private async Task<HttpStatusCode> RefreshStatusAsync(string refreshToken)
    {
        using var http = backend.CreateClient();
        using var resp = await http.PostAsJsonAsync("api/v1/auth/refresh", new RefreshRequest(refreshToken), ApiClient.Json);
        return resp.StatusCode;
    }

    private bool UserExists(long id)
    {
        using var scope = backend.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Any(u => u.Id == id);
    }

    private static async Task AssertNoTokensAsync(ITokenStore tokens)
    {
        var (access, refresh) = await tokens.LoadAsync();
        Assert.Null(access);
        Assert.Null(refresh);
    }

    // ------------------------------------------------------------------ cerrar sesión (A4)

    [Fact]
    public async Task CerrarSesion_TrasAscender_JugarComoInvitadoCreaUnInvitadoNuevo()
    {
        var phone = await GuestAsync("Ascendida");
        var email = NewEmail();
        var upgrade = new AuthViewModel(phone.Api, phone.Nav) { Mode = AuthViewModel.UpgradeMode, Email = email, Password = Password };
        await upgrade.SubmitCommand.ExecuteAsync(null);
        Assert.Null(upgrade.Error);
        var account = await phone.Api.GetProfileAsync();
        Assert.False(account.IsGuest);
        var (_, refresh) = await phone.Tokens.LoadAsync();

        var settings = Settings(phone);
        await settings.LoadCommand.ExecuteAsync(null);
        Assert.Equal(email, settings.AccountLabel);
        await settings.LogoutCommand.ExecuteAsync(null);

        Assert.Equal("//onboarding", phone.Nav.Routes[^1]);
        Assert.False(phone.Api.HasSession);
        await AssertNoTokensAsync(phone.Tokens);
        Assert.Equal(1, phone.Device.Rotations); // la cuenta tenía email: el teléfono estrena identidad
        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshStatusAsync(refresh!)); // revocado en el servidor

        // «¡Jugar ya!» en el mismo teléfono crea un invitado NUEVO: nunca entra a la cuenta registrada.
        await new OnboardingViewModel(phone.Api, phone.Device, phone.Nav) { DisplayName = "Nuevo" }
            .PlayAsGuestCommand.ExecuteAsync(null);
        var guest = await phone.Api.GetProfileAsync();
        Assert.True(guest.IsGuest);
        Assert.NotEqual(account.Id, guest.Id);

        // La cuenta registrada sigue intacta y se entra con su contraseña.
        var back = await backend.NewApiClient(out _).LoginAsync(email, Password);
        Assert.Equal(account.Id, back.Profile.Id);
    }

    [Fact]
    public async Task CerrarSesion_DeInvitado_ConservaElDispositivo_YVuelveASuCuenta()
    {
        var phone = await GuestAsync("Invitada");
        var before = await phone.Api.GetProfileAsync();
        phone.Prefs.Set(PracticeViewModel.PackKey, "{}"); // repaso guardado de esta cuenta

        var settings = Settings(phone);
        await settings.LoadCommand.ExecuteAsync(null);
        Assert.True(settings.IsGuest);
        Assert.Equal(L.Settings_Guest, settings.AccountLabel);
        await settings.LogoutCommand.ExecuteAsync(null);

        Assert.Equal(0, phone.Device.Rotations); // un invitado no tiene contraseña: su teléfono es su llave
        Assert.False(phone.Api.HasSession);
        Assert.Null(phone.Prefs.Get(PracticeViewModel.PackKey)); // el repaso (con respuestas) no queda a la vista

        await new OnboardingViewModel(phone.Api, phone.Device, phone.Nav).PlayAsGuestCommand.ExecuteAsync(null);
        Assert.Equal(before.Id, (await phone.Api.GetProfileAsync()).Id);
    }

    [Fact]
    public async Task CerrarSesion_ConElAccessTokenVencido_RevocaElRefreshTokenVigente()
    {
        var phone = await GuestAsync("Vencida");
        var me = await phone.Api.GetProfileAsync();
        var expired = 0;
        phone.Api.SessionExpired += (_, _) => expired++;
        ExpireAccessToken(phone.Api);

        await phone.Api.LogoutAsync();

        // Para avisar al servidor tuvo que refrescar: el refresh token nuevo también quedó revocado.
        Assert.False(phone.Api.HasSession);
        await AssertNoTokensAsync(phone.Tokens);
        Assert.Equal(0, expired); // cerrar sesión no es "la sesión venció"
        using var scope = backend.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == me.Id && t.RevokedAtUtc == null));
    }

    [Fact]
    public async Task CerrarSesion_SinRed_IgualCierraLaSesionEnElTelefono()
    {
        var tokens = new InMemoryTokenStore();
        await tokens.SaveAsync("access-de-prueba", "refresh-de-prueba");
        var api = new ApiClient(new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, tokens);
        await api.InitializeAsync();
        Assert.True(api.HasSession);

        await api.LogoutAsync();

        Assert.False(api.HasSession);
        await AssertNoTokensAsync(tokens);
    }

    // ------------------------------------------------------------------ recuperar la contraseña (A6)

    [Fact]
    public async Task OlvideMiContrasena_ConElCodigoDelCorreo_CambiaLaContrasenaYEntra()
    {
        var email = NewEmail();
        var registered = await backend.NewApiClient(out _).RegisterAsync(email, Password, "Olvidadiza");

        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        var auth = new AuthViewModel(api, nav) { Email = email, Password = "lo-que-habia" };
        auth.SwitchModeCommand.Execute(AuthViewModel.ForgotMode);
        Assert.True(auth.IsForgot);
        Assert.False(auth.ShowPassword);
        Assert.Equal(string.Empty, auth.Password);
        Assert.Equal(L.Auth_SendCode, auth.SubmitText);

        await auth.SubmitCommand.ExecuteAsync(null);
        Assert.Null(auth.Error);
        Assert.True(auth.IsReset);
        Assert.Equal(L.Auth_CodeSent(email), auth.Message);
        Assert.Equal(L.Auth_ChangePassword, auth.SubmitText);
        Assert.Empty(nav.Routes); // todavía no entra

        auth.Code = await backend.Emails.WaitForCodeAsync(email);
        auth.Password = NewPassword;
        await auth.SubmitCommand.ExecuteAsync(null);

        Assert.Null(auth.Error);
        Assert.Equal("//home", nav.Routes[^1]);
        Assert.True(api.HasSession);
        Assert.Equal(registered.Profile.Id, (await api.GetProfileAsync()).Id);
        var old = await Assert.ThrowsAsync<ApiException>(() => backend.NewApiClient(out _).LoginAsync(email, Password));
        Assert.Equal("bad_credentials", old.Code);
        Assert.Equal(registered.Profile.Id, (await backend.NewApiClient(out _).LoginAsync(email, NewPassword)).Profile.Id);
    }

    [Fact]
    public async Task OlvideMiContrasena_CodigoIncorrectoOContrasenaDebil_MensajesDeLaApp()
    {
        var email = NewEmail();
        await backend.NewApiClient(out _).RegisterAsync(email, Password, "Despistado");
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        var auth = new AuthViewModel(api, nav) { Email = email };
        auth.SwitchModeCommand.Execute(AuthViewModel.ForgotMode);
        await auth.SubmitCommand.ExecuteAsync(null);
        var code = await backend.Emails.WaitForCodeAsync(email);

        auth.Code = code == "000000" ? "111111" : "000000";
        auth.Password = NewPassword;
        await auth.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(L.Auth_InvalidCode, auth.Error);
        Assert.False(api.HasSession);

        auth.Code = code;
        auth.Password = "corta";
        await auth.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(L.Auth_WeakPassword, auth.Error);

        auth.Password = NewPassword;
        await auth.SubmitCommand.ExecuteAsync(null);
        Assert.Null(auth.Error);
        Assert.Equal("//home", nav.Routes[^1]);
    }

    [Fact]
    public async Task CambiarLaContrasena_CierraLaSesionDelOtroTelefono()
    {
        var email = NewEmail();
        var phone = backend.NewApiClient(out var phoneTokens);
        await phone.RegisterAsync(email, Password, "DosTelefonos");
        var expired = 0;
        phone.SessionExpired += (_, _) => expired++;

        // Desde otro teléfono se recupera la contraseña: el servidor revoca todos los refresh tokens.
        var other = backend.NewApiClient(out _);
        await other.ForgotPasswordAsync(email);
        await other.ResetPasswordAsync(email, await backend.Emails.WaitForCodeAsync(email), NewPassword);

        // Al vencer el access token del primero, el refresh ya no sirve: la app vuelve a la entrada.
        ExpireAccessToken(phone);
        var e = await Assert.ThrowsAsync<ApiException>(() => phone.GetProfileAsync());
        Assert.Equal(401, e.Status);
        Assert.Equal(1, expired);
        Assert.False(phone.HasSession);
        await AssertNoTokensAsync(phoneTokens);
    }

    [Fact]
    public async Task VariosPedidosConElTokenVencido_RefrescanUnaVez_YNoCierranLaSesion()
    {
        // El servidor rota el refresh token en cada uso: si cada pedido refrescara por su cuenta, el segundo
        // llegaría con el refresh ya rotado (401) y la app cerraría la sesión sin motivo.
        var phone = await GuestAsync("Paralela");
        var expired = 0;
        phone.Api.SessionExpired += (_, _) => expired++;
        ExpireAccessToken(phone.Api);

        var profiles = await Task.WhenAll(
            phone.Api.GetProfileAsync(), phone.Api.GetProfileAsync(), phone.Api.GetProfileAsync());

        Assert.All(profiles, p => Assert.Equal(profiles[0].Id, p.Id));
        Assert.Equal(0, expired);
        Assert.True(phone.Api.HasSession);
        Assert.Equal(profiles[0].Id, (await phone.Api.GetProfileAsync()).Id);
    }

    // ------------------------------------------------------------------ borrar la cuenta (B1)

    [Fact]
    public async Task BorrarCuenta_Invitado_SoloConfirma_YVuelveALaEntrada()
    {
        var phone = await GuestAsync("Borrable");
        var me = await phone.Api.GetProfileAsync();
        phone.Prefs.Set(PracticeViewModel.PackKey, "{}");
        var reminders = new FakeReminders();
        var settings = new SettingsViewModel(phone.Api, reminders, phone.Prefs, phone.Nav,
            new AccountSession(phone.Api, phone.Prefs, phone.Device, reminders: reminders));
        await settings.LoadCommand.ExecuteAsync(null);
        Assert.False(settings.DeleteNeedsPassword);

        settings.AskDeleteAccountCommand.Execute(null);
        Assert.True(settings.IsConfirmingDelete);
        await settings.ConfirmDeleteAccountCommand.ExecuteAsync(null);

        Assert.Null(settings.Error);
        Assert.False(settings.IsConfirmingDelete);
        Assert.Equal("//onboarding", phone.Nav.Routes[^1]);
        Assert.False(phone.Api.HasSession);
        await AssertNoTokensAsync(phone.Tokens);
        Assert.False(UserExists(me.Id));
        Assert.Null(phone.Prefs.Get(PracticeViewModel.PackKey));
        Assert.Equal(1, phone.Device.Rotations);
        Assert.True(reminders.Cancelled); // ya no hay racha que recordar
    }

    [Fact]
    public async Task BorrarCuenta_ConEmail_ExigeLaContrasenaCorrecta()
    {
        var api = backend.NewApiClient(out var tokens);
        var email = NewEmail();
        var registered = await api.RegisterAsync(email, Password, "ConCorreo");
        var phone = new Phone(api, tokens, new FakeNav(), new FakeDevice(), new InMemoryPreferences());
        var settings = Settings(phone);
        await settings.LoadCommand.ExecuteAsync(null);
        Assert.True(settings.DeleteNeedsPassword);

        settings.AskDeleteAccountCommand.Execute(null);
        await settings.ConfirmDeleteAccountCommand.ExecuteAsync(null); // sin contraseña ni lo intenta
        Assert.Equal(L.Settings_DeletePasswordRequired, settings.Error);

        settings.DeletePassword = "no-es-la-clave";
        await settings.ConfirmDeleteAccountCommand.ExecuteAsync(null);
        Assert.Equal(L.Account_InvalidPassword, settings.Error);
        Assert.True(api.HasSession);
        Assert.True(UserExists(registered.Profile.Id));
        Assert.Empty(phone.Nav.Routes);

        settings.CancelDeleteAccountCommand.Execute(null);
        Assert.False(settings.IsConfirmingDelete);
        Assert.Null(settings.Error);

        settings.AskDeleteAccountCommand.Execute(null);
        settings.DeletePassword = Password;
        await settings.ConfirmDeleteAccountCommand.ExecuteAsync(null);
        Assert.Null(settings.Error);
        Assert.Equal("//onboarding", phone.Nav.Routes[^1]);
        Assert.False(UserExists(registered.Profile.Id));
        var e = await Assert.ThrowsAsync<ApiException>(() => backend.NewApiClient(out _).LoginAsync(email, Password));
        Assert.Equal("bad_credentials", e.Code);
    }

    [Fact]
    public async Task BorrarCuenta_SinElPerfilCargado_IgualPideLaContrasena()
    {
        var api = backend.NewApiClient(out var tokens);
        var registered = await api.RegisterAsync(NewEmail(), Password, "SinPerfil");
        var phone = new Phone(api, tokens, new FakeNav(), new FakeDevice(), new InMemoryPreferences());
        var settings = Settings(phone); // sin LoadAsync: como si Ajustes se hubiera abierto sin red

        settings.AskDeleteAccountCommand.Execute(null);
        await settings.ConfirmDeleteAccountCommand.ExecuteAsync(null);

        Assert.True(settings.DeleteNeedsPassword);
        Assert.Equal(L.Settings_DeletePasswordRequired, settings.Error);
        Assert.True(UserExists(registered.Profile.Id));
        Assert.Empty(phone.Nav.Routes);
    }

    // ------------------------------------------------------------------ comprar en la web (B2)

    [Fact]
    public async Task ComprarEnLaWeb_ElCodigoAbreElPortalConLaCuentaDelInvitado_UnaSolaVez()
    {
        var phone = await GuestAsync("Web");
        var me = await phone.Api.GetProfileAsync();
        var opener = new FakeLinkOpener();
        var clipboard = new FakeClipboard();
        var links = new AppLinks(new Uri(phone.Api.BaseUrl));
        var vm = new WebStoreViewModel(phone.Api, links, phone.Nav, opener, clipboard);

        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Matches("^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{8}$", vm.Code);
        Assert.Equal($"{vm.Code![..4]} {vm.Code[4..]}", vm.CodeDisplay);
        Assert.False(vm.IsExpired);
        Assert.Equal(new Uri(new Uri(phone.Api.BaseUrl), "portal"), vm.PortalUrl);

        await vm.OpenPortalCommand.ExecuteAsync(null);
        Assert.Equal(vm.PortalUrl, Assert.Single(opener.Opened));
        await vm.CopyCodeCommand.ExecuteAsync(null);
        Assert.Equal(vm.Code, clipboard.Text);
        Assert.Equal(L.WebStore_Copied, vm.Message);

        // El portal canjea el código (aunque lo escriban con el espacio) por una sesión de ESTA cuenta…
        var session = await backend.NewApiClient(out _).PortalLoginAsync(vm.CodeDisplay!);
        Assert.Equal(me.Id, session.Profile.Id);
        Assert.True(session.Profile.IsGuest);
        // …una sola vez.
        var reuse = await Assert.ThrowsAsync<ApiException>(() => backend.NewApiClient(out _).PortalLoginAsync(vm.Code!));
        Assert.Equal("invalid_code", reuse.Code);
        Assert.Equal(L.Auth_InvalidCode, ApiErrors.Message(reuse));
    }

    [Fact]
    public async Task ComprarEnLaWeb_AlVencer_PideOtroCodigo_YElAnteriorDejaDeValer()
    {
        var phone = await GuestAsync("Reloj");
        var clock = new ManualClock();
        var vm = new WebStoreViewModel(phone.Api, new AppLinks(new Uri(phone.Api.BaseUrl)), phone.Nav, clock: clock);

        await vm.LoadCommand.ExecuteAsync(null);
        var first = vm.Code!;
        Assert.Equal(L.WebStore_ExpiresAt(clock.GetLocalNow().AddMinutes(10).ToString("HH:mm",
            System.Globalization.CultureInfo.InvariantCulture)), vm.ExpiresText);

        await vm.LoadCommand.ExecuteAsync(null); // vigente: no pide otro
        Assert.Equal(first, vm.Code);

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(vm.IsExpired);
        Assert.Equal(L.WebStore_Expired, vm.ExpiresText);

        await vm.LoadCommand.ExecuteAsync(null); // al volver a la pantalla: uno nuevo
        Assert.NotEqual(first, vm.Code);
        Assert.False(vm.IsExpired);
        var stale = await Assert.ThrowsAsync<ApiException>(() => backend.NewApiClient(out _).PortalLoginAsync(first));
        Assert.Equal("invalid_code", stale.Code);
    }

    [Fact]
    public async Task ComprarEnLaWeb_ApareceEnTiendaYAjustes_SoloSiLaCompilacionLoOfrece()
    {
        var phone = await GuestAsync("Opciones");
        var on = new AppLinks(new Uri(phone.Api.BaseUrl));
        var off = new AppLinks(new Uri(phone.Api.BaseUrl), webStoreEnabled: false);

        Assert.True(Settings(phone, on).ShowWebStore);
        Assert.False(Settings(phone, off).ShowWebStore);
        Assert.True(new StoreViewModel(phone.Api, new FakePurchaser(), new FakeAds(), nav: phone.Nav, links: on).ShowWebStore);
        Assert.False(new StoreViewModel(phone.Api, new FakePurchaser(), new FakeAds(), nav: phone.Nav, links: off).ShowWebStore);

        var store = new StoreViewModel(phone.Api, new FakePurchaser(), new FakeAds(), nav: phone.Nav, links: on);
        await store.GoWebStoreCommand.ExecuteAsync(null);
        Assert.Equal("webstore", phone.Nav.Routes[^1]);
        var settings = Settings(phone, on);
        await settings.GoWebStoreCommand.ExecuteAsync(null);
        Assert.Equal("webstore", phone.Nav.Routes[^1]);
    }

    // ------------------------------------------------------------------ política de privacidad (D1)

    [Fact]
    public async Task PoliticaDePrivacidad_SoloConPrivacyUrl_YSeAbreEnElNavegador()
    {
        var phone = await GuestAsync("Privada");
        var opener = new FakeLinkOpener();
        var withPolicy = Settings(phone, new AppLinks(new Uri(phone.Api.BaseUrl), "https://midominio.com/privacidad"), opener);
        Assert.True(withPolicy.HasPrivacyPolicy);
        await withPolicy.OpenPrivacyCommand.ExecuteAsync(null);
        Assert.Equal(new Uri("https://midominio.com/privacidad"), Assert.Single(opener.Opened));

        Assert.False(Settings(phone, new AppLinks(new Uri(phone.Api.BaseUrl))).HasPrivacyPolicy);
        Assert.False(Settings(phone, new AppLinks(new Uri(phone.Api.BaseUrl), "   ")).HasPrivacyPolicy);

        opener.Succeeds = false;
        await withPolicy.OpenPrivacyCommand.ExecuteAsync(null);
        Assert.Equal(L.WebStore_OpenFailed, withPolicy.Error);
    }

    // ------------------------------------------------------------------ nombres moderados (A7)

    [Fact]
    public async Task NombreNoPermitido_MensajeDeLaApp_EnLaEntradaElRegistroYElPerfil()
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        var onboarding = new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = "mierda" };
        await onboarding.PlayAsGuestCommand.ExecuteAsync(null);
        Assert.Equal(L.Error_NameNotAllowed, onboarding.Error);
        Assert.False(api.HasSession);
        Assert.Empty(nav.Routes);

        var register = new AuthViewModel(api, nav)
        {
            Mode = AuthViewModel.RegisterMode, Email = NewEmail(), Password = Password, DisplayName = "Llama 5551234"
        };
        await register.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(L.Error_NameNotAllowed, register.Error);
        Assert.False(api.HasSession);

        // En el perfil: el nombre no permitido se rechaza y queda el de antes.
        var phone = await GuestAsync("Perfilada");
        var profile = new ProfileViewModel(phone.Api, phone.Nav);
        await profile.LoadCommand.ExecuteAsync(null);
        profile.EditNameCommand.Execute(null);
        Assert.True(profile.IsEditingName);
        Assert.Equal("Perfilada", profile.NewName);
        profile.NewName = "www.juegos.com";
        await profile.SaveNameCommand.ExecuteAsync(null);
        Assert.Equal(L.Error_NameNotAllowed, profile.Error);
        Assert.True(profile.IsEditingName);
        Assert.Equal("Perfilada", (await phone.Api.GetProfileAsync()).DisplayName);

        profile.NewName = "x";
        await profile.SaveNameCommand.ExecuteAsync(null);
        Assert.Equal(L.Error_BadName, profile.Error);

        profile.NewName = "  Nuevo Nombre  ";
        await profile.SaveNameCommand.ExecuteAsync(null);
        Assert.Null(profile.Error);
        Assert.False(profile.IsEditingName);
        Assert.Equal(L.Profile_NameSaved, profile.Message);
        Assert.Equal("Nuevo Nombre", profile.Profile!.DisplayName);
    }

    [Fact]
    public async Task Ascender_ConUnNombreViejoNoPermitido_PideCambiarloEnElPerfil()
    {
        var phone = await GuestAsync("Antiguo");
        var me = await phone.Api.GetProfileAsync();
        using (var scope = backend.Services.CreateScope())
        {
            // Un nombre de antes de la moderación.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Users.Where(u => u.Id == me.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "mierda"));
        }

        var auth = new AuthViewModel(phone.Api, phone.Nav) { Mode = AuthViewModel.UpgradeMode, Email = NewEmail(), Password = Password };
        await auth.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(L.Auth_UpgradeNameNotAllowed, auth.Error);
        Assert.True((await phone.Api.GetProfileAsync()).IsGuest);
    }

    private static void ExpireAccessToken(ApiClient api) =>
        typeof(ApiClient).GetField("_accessToken", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(api, "token-vencido");
}

/// <summary>Reloj manual para lo que depende de la hora (vencimiento del código del portal).</summary>
public sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 13, 15, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan by) => _now += by;
}
