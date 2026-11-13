using System.Net;
using System.Net.Http.Json;
using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Core.Tests;

/// <summary>Carpeta temporal propia de cada prueba (se borra al terminar).</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"braintrain-img-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); } catch { /* best effort */ }
    }
}

/// <summary>
/// API simulada del repaso: un pack fijo con una pregunta con imagen que baja bien, otra cuya imagen no
/// existe y una sin imagen. También sirve una "imagen" que en realidad es HTML.
/// </summary>
public sealed class ReviewServer : HttpMessageHandler
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    public const string WithImage = "¿Qué figura sigue?";
    public const string BrokenImage = "¿Cuál es distinta?";
    public const string NoImage = "¿Cuántos meses tienen 28 días?";

    /// <summary>Sin red: cualquier pedido falla.</summary>
    public bool Offline { get; set; }

    public int ImageRequests { get; private set; }

    public ApiClient Client() =>
        new(new HttpClient(this) { BaseAddress = new Uri("http://api.test/") }, new InMemoryTokenStore());

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Offline)
            throw new HttpRequestException("sin red");
        switch (request.RequestUri!.AbsolutePath)
        {
            case "/api/v1/practice/pack":
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        generatedAtUtc = DateTime.UtcNow,
                        availableCount = 3,
                        questions = new[]
                        {
                            Question(1, WithImage, "img/q/a.png"),
                            Question(2, BrokenImage, "img/q/roto.png"),
                            Question(3, NoImage, null)
                        }
                    }, options: ApiClient.Json)
                });
            case "/img/q/a.png":
                ImageRequests++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Png) { Headers = { ContentType = new("image/png") } }
                });
            case "/img/q/html.png":
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<html>portal cautivo</html>", System.Text.Encoding.UTF8, "text/html")
                });
            default:
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static object Question(int id, string text, string? imageUrl) => new
    {
        id, categoryId = 1, type = "MultipleChoice", difficulty = 1, text, imageUrl,
        choices = new[] { new { id = id * 10 + 1, text = "Una" }, new { id = id * 10 + 2, text = "Otra" } },
        correctChoiceId = id * 10 + 2,
        explanation = "Porque sí.",
        funFact = (string?)null
    };
}

/// <summary>Imágenes del repaso en disco (D3) y limpieza del repaso al salir de la cuenta.</summary>
public class PracticeImageCacheTests
{
    [Fact]
    public async Task ConConexion_GuardaLasImagenes_YSinConexionLasUsa()
    {
        using var dir = new TempDir();
        var cache = new PracticeImageCache(dir.Path);
        var server = new ReviewServer();
        var api = server.Client();
        var prefs = new InMemoryPreferences();

        var online = new PracticeViewModel(api, prefs, images: cache);
        await online.LoadAsync();
        Assert.False(online.IsOffline);
        Assert.Equal(3, online.Pool.Count); // con conexión se ven todas
        var local = cache.TryGetLocalPath("img/q/a.png");
        Assert.NotNull(local);
        Assert.StartsWith(dir.Path, local);
        Assert.Equal(ReviewServer.Png, await File.ReadAllBytesAsync(local));
        Assert.Null(cache.TryGetLocalPath("img/q/roto.png"));
        // La guardada se usa aunque haya red; la que no se pudo guardar, desde la API.
        Assert.Equal(local, online.ImageFor("img/q/a.png"));
        Assert.Equal("http://api.test/img/q/roto.png", online.ImageFor("img/q/roto.png"));

        server.Offline = true;
        var offline = new PracticeViewModel(api, prefs, images: cache);
        await offline.LoadAsync();
        Assert.True(offline.IsOffline);
        Assert.Null(offline.Error);
        Assert.True(offline.HasQuestion);
        // Sin conexión, la pregunta cuya imagen no se guardó se omite (no se entendería sin ella).
        Assert.Equal(new[] { ReviewServer.NoImage, ReviewServer.WithImage }.Order(), offline.Pool.Select(q => q.Text).Order());
        Assert.DoesNotContain(offline.Pool, q => q.Text == ReviewServer.BrokenImage);
        Assert.Equal(local, offline.ImageFor("img/q/a.png"));
        Assert.Equal(1, server.ImageRequests); // se bajó una sola vez
    }

    [Fact]
    public async Task SinConexionYSinNingunaImagenGuardada_PideConexion()
    {
        using var dir = new TempDir();
        var server = new ReviewServer();
        var prefs = new InMemoryPreferences();
        // El pack se guardó en un teléfono sin caché de imágenes (o el sistema la vació).
        await new PracticeViewModel(server.Client(), prefs).LoadAsync();
        prefs.Set(PracticeViewModel.PackKey, prefs.Get(PracticeViewModel.PackKey)!
            .Replace("\"imageUrl\":null", "\"imageUrl\":\"img/q/a.png\"", StringComparison.Ordinal));

        server.Offline = true;
        var vm = new PracticeViewModel(server.Client(), prefs, images: new PracticeImageCache(dir.Path));
        await vm.LoadAsync();

        Assert.Equal(L.Practice_NeedConnection, vm.Error);
        Assert.False(vm.HasQuestion);
        Assert.Empty(vm.Choices);
    }

    [Fact]
    public async Task SoloSeGuardanImagenesDeLaApi()
    {
        using var dir = new TempDir();
        var cache = new PracticeImageCache(dir.Path);
        var saved = await cache.SyncAsync(new ReviewServer().Client(),
            ["img/q/html.png", "https://otro.com/x.png", "//otro.com/x.png", "/img/q/a.png", "../a.png", "img/q/../a.png",
             null, "img/q/a.png", "img/q/a.png"]);

        Assert.Equal(1, saved);
        Assert.Single(Directory.GetFiles(dir.Path));
        Assert.Null(cache.TryGetLocalPath("img/q/html.png")); // HTML disfrazado de imagen
        Assert.Null(cache.TryGetLocalPath("https://otro.com/x.png"));
        Assert.Null(cache.TryGetLocalPath("../a.png"));
        Assert.EndsWith(".png", cache.TryGetLocalPath("img/q/a.png"));
    }

    [Fact]
    public async Task AlCambiarElRepaso_SeBorranLasImagenesQueYaNoUsa()
    {
        using var dir = new TempDir();
        var cache = new PracticeImageCache(dir.Path);
        var server = new ReviewServer();
        var api = server.Client();

        Assert.Equal(1, await cache.SyncAsync(api, ["img/q/a.png"]));
        Assert.Equal(1, await cache.SyncAsync(api, ["img/q/a.png"])); // ya estaba: no se vuelve a bajar
        Assert.Equal(1, server.ImageRequests);

        Assert.Equal(0, await cache.SyncAsync(api, []));
        Assert.Empty(Directory.GetFiles(dir.Path));

        await cache.SyncAsync(api, ["img/q/a.png"]);
        cache.Clear();
        Assert.False(Directory.Exists(dir.Path));
        Assert.Null(cache.TryGetLocalPath("img/q/a.png"));
    }

    [Fact]
    public async Task CerrarSesion_BorraElRepasoGuardadoYSusImagenes()
    {
        using var dir = new TempDir();
        var cache = new PracticeImageCache(dir.Path);
        await cache.SyncAsync(new ReviewServer().Client(), ["img/q/a.png"]);
        var prefs = new InMemoryPreferences();
        prefs.Set(PracticeViewModel.PackKey, "{}");
        prefs.Set(PracticeViewModel.LegacyPackKey, "{}");
        var device = new FakeDevice();
        var api = new ApiClient(new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, new InMemoryTokenStore());

        await new AccountSession(api, prefs, device, cache).LogoutAsync(accountHadEmail: false);

        Assert.Null(prefs.Get(PracticeViewModel.PackKey));
        Assert.Null(prefs.Get(PracticeViewModel.LegacyPackKey));
        Assert.False(Directory.Exists(dir.Path));
        Assert.Equal(0, device.Rotations);

        await new AccountSession(api, prefs, device, cache).LogoutAsync(accountHadEmail: true);
        Assert.Equal(1, device.Rotations);
    }

    [Fact]
    public async Task ElPackDeAntesDelRepaso_SeDescarta()
    {
        var prefs = new InMemoryPreferences();
        prefs.Set(PracticeViewModel.LegacyPackKey, "{\"questions\":[]}");
        var vm = new PracticeViewModel(new ReviewServer { Offline = true }.Client(), prefs);

        await vm.LoadAsync();

        Assert.Null(prefs.Get(PracticeViewModel.LegacyPackKey));
        Assert.Equal(L.Practice_NeedConnection, vm.Error); // sin red y sin repaso nuevo guardado
    }

    [Fact]
    public async Task IdentidadDelDispositivo_SeGuardaYRota()
    {
        var prefs = new InMemoryPreferences();
        var identity = new DeviceIdentity(prefs);

        var first = await identity.GetDeviceIdAsync();
        Assert.StartsWith("maui-", first);
        Assert.Equal(first, await identity.GetDeviceIdAsync());
        Assert.Equal(first, prefs.Get(DeviceIdentity.Key)); // la misma clave de siempre: los invitados no se pierden

        var rotated = await identity.RotateAsync();
        Assert.NotEqual(first, rotated);
        Assert.Equal(rotated, await new DeviceIdentity(prefs).GetDeviceIdAsync());
    }
}

/// <summary>Repaso (A3/D3) contra el backend real: vacío hasta terminar una partida y el límite de 2 minutos.</summary>
public class PracticeReviewE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<(ApiClient Api, FakeNav Nav)> GuestAsync(string name)
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }.PlayAsGuestCommand.ExecuteAsync(null);
        return (api, nav);
    }

    private static async Task<GameFlow> StartQuickGameAsync(ApiClient api, FakeNav nav)
    {
        var flow = new GameFlow();
        await new HomeViewModel(api, flow, nav).PlayQuickCommand.ExecuteAsync(null);
        Assert.NotNull(flow.CurrentGame);
        return flow;
    }

    private static async Task FinishGameAsync(ApiClient api, GameFlow flow, FakeNav nav)
    {
        var quiz = new QuizViewModel(api, flow, nav);
        quiz.Start();
        for (var i = 0; i < flow.CurrentGame!.Questions.Count; i++)
        {
            quiz.SelectChoiceCommand.Execute(quiz.Choices[0]);
            await quiz.ConfirmCommand.ExecuteAsync(null);
        }
        quiz.Dispose();
        Assert.NotNull(flow.LastResult);
    }

    [Fact]
    public async Task RepasoVacio_HastaTerminarUnaPartida_YLuegoSeLlena()
    {
        var (api, nav) = await GuestAsync("Repaso");
        var prefs = new InMemoryPreferences();

        var vm = new PracticeViewModel(api, prefs);
        await vm.LoadAsync();
        Assert.True(vm.IsEmpty); // "Juega partidas para desbloquear el repaso"
        Assert.False(vm.HasQuestion);
        Assert.Empty(vm.Choices);
        Assert.Null(vm.Error);
        Assert.Equal(0, vm.AvailableCount);
        Assert.Null(vm.AvailableText);
        Assert.Null(prefs.Get(PracticeViewModel.PackKey));

        // Una partida empezada pero sin terminar todavía no cuenta: sus respuestas no se revelaron.
        var flow = await StartQuickGameAsync(api, nav);
        await vm.LoadAsync();
        Assert.True(vm.IsEmpty);

        await FinishGameAsync(api, flow, nav);
        var servedIds = flow.CurrentGame!.Questions.Select(q => q.Id).ToHashSet();
        var servedTexts = flow.CurrentGame.Questions.Select(q => q.Text).ToHashSet();
        await vm.LoadAsync(); // el pack vacío no gastó el cupo de 2 minutos

        Assert.False(vm.IsEmpty);
        Assert.True(vm.HasQuestion);
        Assert.Null(vm.Error);
        Assert.Equal(servedIds.Count, vm.AvailableCount);
        Assert.Equal(L.Practice_Available(servedIds.Count), vm.AvailableText);
        Assert.Contains(vm.QuestionText, servedTexts);
        Assert.Equal(servedIds.Order(), vm.Pool.Select(q => q.Id).Order());
        Assert.NotNull(prefs.Get(PracticeViewModel.PackKey));
    }

    [Fact]
    public async Task OtroRepasoAntesDeDosMinutos_UsaElGuardado_YSinGuardadoLoExplica()
    {
        var (api, nav) = await GuestAsync("Apurada");
        var flow = await StartQuickGameAsync(api, nav);
        await FinishGameAsync(api, flow, nav);
        var prefs = new InMemoryPreferences();
        await new PracticeViewModel(api, prefs).LoadAsync();

        // El servidor no da otro pack hasta dentro de 2 minutos (429): la app sigue con el guardado.
        var again = new PracticeViewModel(api, prefs);
        await again.LoadAsync();
        Assert.Null(again.Error);
        Assert.False(again.IsOffline);
        Assert.True(again.HasQuestion);

        // En un teléfono sin el repaso guardado, explica que hay que esperar.
        var other = new PracticeViewModel(api, new InMemoryPreferences());
        await other.LoadAsync();
        Assert.Equal(L.Practice_RateLimited, other.Error);
        Assert.False(other.HasQuestion);
    }

    [Fact]
    public async Task LaImagenDeUnaPregunta_SeGuardaDesdeElServidorReal()
    {
        var (api, _) = await GuestAsync("Imagenes");
        using var dir = new TempDir();
        var cache = new PracticeImageCache(dir.Path);

        var saved = await cache.SyncAsync(api, ["img/q/p1.png", "img/q/no-existe.png"]);

        Assert.Equal(1, saved);
        var local = cache.TryGetLocalPath("img/q/p1.png");
        Assert.NotNull(local);
        var bytes = await File.ReadAllBytesAsync(local);
        Assert.Equal(ReviewServer.Png[..8], bytes[..8]); // firma PNG
        Assert.Null(cache.TryGetLocalPath("img/q/no-existe.png"));
    }
}
