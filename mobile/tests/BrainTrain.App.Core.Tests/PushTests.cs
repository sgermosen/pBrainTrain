using System.Net;
using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using DeviceToken = BrainTrain.Domain.DeviceToken;
using StorePlatform = BrainTrain.Domain.StorePlatform;

namespace BrainTrain.App.Core.Tests;

/// <summary>Push simulado de la plataforma (FCM / APNs).</summary>
public sealed class FakePushService(string? platform = StorePlatforms.GooglePlay) : IPushService
{
    public string? Platform { get; } = platform;
    public string? Token { get; set; } = $"fcm-{Guid.NewGuid():N}";
    public bool FailPermission { get; set; }
    public bool FailToken { get; set; }
    public int PermissionRequests { get; private set; }
    public int TokenRequests { get; private set; }

    /// <summary>Si se fija, el diálogo de permiso queda abierto hasta que se complete.</summary>
    public TaskCompletionSource<bool>? PermissionDialog { get; set; }

    public event EventHandler<string>? TokenChanged;

    public Task<bool> RequestPermissionAsync()
    {
        PermissionRequests++;
        if (FailPermission)
            throw new InvalidOperationException("La plataforma no pudo mostrar el permiso.");
        return PermissionDialog?.Task ?? Task.FromResult(true);
    }

    public Task<string?> GetTokenAsync(CancellationToken ct = default)
    {
        TokenRequests++;
        return FailToken
            ? throw new InvalidOperationException("La plataforma no entregó el token.")
            : Task.FromResult(Token);
    }

    /// <summary>La plataforma rota el token por su cuenta (FCM OnNewToken).</summary>
    public void Rotate(string token)
    {
        Token = token;
        TokenChanged?.Invoke(this, token);
    }
}

/// <summary>
/// Registro del token push en POST /api/v1/me/devices (C6): con sesión, una vez por cuenta y token,
/// otra vez si la plataforma lo rota, y sin romper nunca la app si algo falla.
/// </summary>
public class PushRegistrationTests
{
    [Fact]
    public async Task ConSesion_PideElPermisoUnaVez_YRegistraElTokenUnaVez()
    {
        var server = new FakeApiServer();
        var api = await server.LoggedClientAsync();
        var push = new FakePushService(StorePlatforms.GooglePlay);
        var prefs = new InMemoryPreferences();
        var registration = new PushRegistration(api, push, prefs);

        Assert.True(await registration.EnsureRegisteredAsync(42));
        Assert.True(await registration.EnsureRegisteredAsync(42)); // Home vuelve a aparecer

        Assert.Equal(1, push.PermissionRequests);
        Assert.Equal("1", prefs.Get(PushRegistration.PermissionAskedKey));
        var sent = Assert.Single(server.DeviceRegistrations);
        Assert.Equal(new DeviceTokenRequest("GooglePlay", push.Token!), sent);
    }

    [Fact]
    public async Task HomeQueCargaDeNuevoConElDialogoAbierto_NoPideElPermisoDosVeces()
    {
        var server = new FakeApiServer();
        var push = new FakePushService { PermissionDialog = new TaskCompletionSource<bool>() };
        var registration = new PushRegistration(await server.LoggedClientAsync(), push, new InMemoryPreferences());

        var first = registration.EnsureRegisteredAsync(42);  // el diálogo de permiso sigue abierto…
        var second = registration.EnsureRegisteredAsync(42); // …y Home vuelve a cargar
        push.PermissionDialog.SetResult(true);

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(1, push.PermissionRequests);
        Assert.Single(server.DeviceRegistrations);
    }

    [Fact]
    public async Task PermisoYaPedidoEnOtraEjecucion_NoSeVuelveAPedir()
    {
        var server = new FakeApiServer();
        var prefs = new InMemoryPreferences();
        prefs.Set(PushRegistration.PermissionAskedKey, "1");
        var push = new FakePushService();

        Assert.True(await new PushRegistration(await server.LoggedClientAsync(), push, prefs).EnsureRegisteredAsync(42));

        Assert.Equal(0, push.PermissionRequests);
        Assert.Single(server.DeviceRegistrations);
    }

    [Fact]
    public async Task iOS_RegistraElTokenComoAppStore()
    {
        var server = new FakeApiServer();
        var push = new FakePushService(StorePlatforms.AppStore) { Token = "a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90" };

        Assert.True(await new PushRegistration(await server.LoggedClientAsync(), push, new InMemoryPreferences())
            .EnsureRegisteredAsync(42));

        Assert.Equal(new DeviceTokenRequest("AppStore", push.Token), Assert.Single(server.DeviceRegistrations));
    }

    [Fact]
    public async Task OtraCuentaEnElMismoTelefono_VuelveARegistrarElToken()
    {
        var server = new FakeApiServer();
        var push = new FakePushService();
        var registration = new PushRegistration(await server.LoggedClientAsync(), push, new InMemoryPreferences());

        await registration.EnsureRegisteredAsync(42);
        await registration.EnsureRegisteredAsync(43); // cerró sesión y entró otro jugador

        Assert.Equal(2, server.DeviceRegistrations.Count);
        Assert.All(server.DeviceRegistrations, d => Assert.Equal(push.Token, d.Token));
    }

    [Fact]
    public async Task TokenRotado_SeRegistraSolo()
    {
        var server = new FakeApiServer();
        var push = new FakePushService();
        var registration = new PushRegistration(await server.LoggedClientAsync(), push, new InMemoryPreferences());
        await registration.EnsureRegisteredAsync(42);

        push.Rotate("fcm-token-nuevo");

        var sent = await server.WaitForDeviceRegistrationsAsync(2);
        Assert.Equal(2, sent.Count);
        Assert.Equal("fcm-token-nuevo", sent[1].Token);
    }

    [Fact]
    public async Task TokenRotadoAntesDeTenerCuenta_NoSeManda()
    {
        var server = new FakeApiServer();
        var push = new FakePushService();
        _ = new PushRegistration(await server.LoggedClientAsync(), push, new InMemoryPreferences());

        push.Rotate("fcm-token-nuevo"); // todavía no se abrió Home: no se sabe de qué cuenta es

        await Task.Delay(100);
        Assert.Empty(server.DeviceRegistrations);
    }

    [Fact]
    public async Task SinSesion_NoHaceNada()
    {
        var server = new FakeApiServer();
        var push = new FakePushService();

        Assert.False(await new PushRegistration(server.Client(), push, new InMemoryPreferences()).EnsureRegisteredAsync(42));

        Assert.Equal(0, push.PermissionRequests);
        Assert.Equal(0, push.TokenRequests);
        Assert.Empty(server.DeviceRegistrations);
    }

    [Fact]
    public async Task CompilacionSinPush_NoPidePermisoNiRegistra()
    {
        var server = new FakeApiServer();
        var prefs = new InMemoryPreferences();
        var registration = new PushRegistration(await server.LoggedClientAsync(), new NoPushService(), prefs);

        Assert.False(registration.IsAvailable);
        Assert.False(await registration.EnsureRegisteredAsync(42));
        Assert.Null(prefs.Get(PushRegistration.PermissionAskedKey));
        Assert.Empty(server.DeviceRegistrations);
    }

    [Fact]
    public async Task PlataformaSinToken_DevuelveFalseSinLanzar()
    {
        var server = new FakeApiServer();
        var failing = new FakePushService { FailToken = true };
        var empty = new FakePushService { Token = null };
        var api = await server.LoggedClientAsync();

        Assert.False(await new PushRegistration(api, failing, new InMemoryPreferences()).EnsureRegisteredAsync(42));
        Assert.False(await new PushRegistration(api, empty, new InMemoryPreferences()).EnsureRegisteredAsync(42));
        Assert.Empty(server.DeviceRegistrations);
    }

    [Fact]
    public async Task PermisoQueFalla_ElTokenSeRegistraIgual_YElPermisoSeReintenta()
    {
        var server = new FakeApiServer();
        var prefs = new InMemoryPreferences();
        var push = new FakePushService { FailPermission = true };

        Assert.True(await new PushRegistration(await server.LoggedClientAsync(), push, prefs).EnsureRegisteredAsync(42));

        Assert.Single(server.DeviceRegistrations);
        Assert.Null(prefs.Get(PushRegistration.PermissionAskedKey)); // se vuelve a pedir la próxima vez
    }

    [Fact]
    public async Task ServidorQueFalla_DevuelveFalse_YLaProximaVezReintenta()
    {
        var server = new FakeApiServer { DevicesStatus = HttpStatusCode.InternalServerError };
        var registration = new PushRegistration(await server.LoggedClientAsync(), new FakePushService(), new InMemoryPreferences());

        Assert.False(await registration.EnsureRegisteredAsync(42));

        server.DevicesStatus = HttpStatusCode.NoContent;
        Assert.True(await registration.EnsureRegisteredAsync(42));
        Assert.Single(server.DeviceRegistrations);
    }

    [Fact]
    public async Task SinRed_DevuelveFalseSinLanzar()
    {
        var tokens = new InMemoryTokenStore();
        await tokens.SaveAsync("access", "refresh");
        var deadApi = new ApiClient(new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, tokens);
        await deadApi.InitializeAsync();

        Assert.False(await new PushRegistration(deadApi, new FakePushService(), new InMemoryPreferences())
            .EnsureRegisteredAsync(42));
    }
}

/// <summary>Registro del token push contra el backend real (la fila queda en DeviceTokens).</summary>
public class PushE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<(ApiClient Api, FakeNav Nav)> LoggedGuestAsync(string name)
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }
            .PlayAsGuestCommand.ExecuteAsync(null);
        return (api, nav);
    }

    [Fact]
    public async Task Home_RegistraElTokenPushDeLaCuentaEnElServidor()
    {
        var (api, nav) = await LoggedGuestAsync("Push");
        var push = new FakePushService(StorePlatforms.GooglePlay);
        var home = new HomeViewModel(api, new GameFlow(), nav,
            push: new PushRegistration(api, push, new InMemoryPreferences()));

        await home.LoadCommand.ExecuteAsync(null);

        Assert.True(await home.PushRegistrationTask);
        Assert.Equal(1, push.PermissionRequests);
        var saved = SavedToken(push.Token!);
        Assert.Equal(home.Profile!.Id, saved.UserId);
        Assert.Equal(StorePlatform.GooglePlay, saved.Platform);
    }

    [Fact]
    public async Task TokenApns_SeGuardaComoAppStore_YPasaALaCuentaQueEntraDespues()
    {
        var (api, _) = await LoggedGuestAsync("Primero");
        var push = new FakePushService(StorePlatforms.AppStore) { Token = Convert.ToHexString(Guid.NewGuid().ToByteArray()).ToLowerInvariant() };
        var registration = new PushRegistration(api, push, new InMemoryPreferences());
        var first = await api.GetProfileAsync();
        Assert.True(await registration.EnsureRegisteredAsync(first.Id));
        Assert.Equal(StorePlatform.AppStore, SavedToken(push.Token).Platform);

        // Mismo teléfono, otra cuenta: el token ahora avisa a la cuenta nueva.
        await api.LogoutAsync();
        await api.GuestLoginAsync($"otro-{Guid.NewGuid():N}", "Segundo");
        var second = await api.GetProfileAsync();
        Assert.True(await registration.EnsureRegisteredAsync(second.Id));

        Assert.Equal(second.Id, SavedToken(push.Token).UserId);
    }

    private DeviceToken SavedToken(string token)
    {
        using var scope = backend.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>().DeviceTokens.Single(t => t.Token == token);
    }
}
