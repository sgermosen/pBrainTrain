using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Core.Tests;

/// <summary>
/// Compras reales (C1) contra el backend verdadero: la compra se cierra en la tienda solo después de
/// que el servidor la acreditó, se recuperan las que quedaron a medias, los pagos pendientes esperan y
/// la tienda muestra el precio local.
/// </summary>
public class StoreFlowE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private Task<ApiClient> GuestAsync() => GuestAsync(backend.NewApiClient(out _));

    private static async Task<ApiClient> GuestAsync(ApiClient api)
    {
        await new OnboardingViewModel(api, new FakeDevice(), new FakeNav()) { DisplayName = "Compras" }
            .PlayAsGuestCommand.ExecuteAsync(null);
        return api;
    }

    /// <summary>Writes down what the app sends to the server.</summary>
    private sealed class Wire : DelegatingHandler
    {
        public List<string> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
            return await base.SendAsync(request, ct);
        }
    }

    private static PlatformPurchase Paid(string productId) =>
        new(StorePlatforms.Test, $"tx-{Guid.NewGuid():N}", "TEST-OK") { ProductId = productId };

    [Fact]
    public async Task Compra_SeCierraEnLaTiendaSoloDespuesDelCanje()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser();
        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        var coins = store.Profile!.Coins;

        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.coins.pack300"));

        Assert.Null(store.Error);
        Assert.Equal(coins + 300, store.Profile!.Coins);
        Assert.Equal(L.Store_CoinsGranted(300), store.Message);
        var closed = Assert.Single(purchaser.Finalized);
        Assert.Equal("braintrain.coins.pack300", closed.ProductId);
        Assert.Empty(purchaser.Unfinished);
    }

    [Fact]
    public async Task ReciboRechazado_NoSeAcreditaNiSeCierra()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser
        {
            NextPurchase = id => new PlatformPurchase(StorePlatforms.Test, $"tx-{Guid.NewGuid():N}", "RECIBO-FALSO") { ProductId = id }
        };
        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        var coins = store.Profile!.Coins;

        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.coins.pack300"));

        Assert.NotNull(store.Error);
        Assert.Empty(purchaser.Finalized); // sin cerrar: la tienda la reembolsa sola
        Assert.Single(purchaser.Unfinished);
        Assert.Equal(coins, (await api.GetProfileAsync()).Coins);
    }

    [Fact]
    public async Task CompraQueQuedoAMedias_SeAcreditaAlAbrirLaTienda()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser();
        purchaser.Unfinished.Add(Paid("braintrain.coins.pack1000")); // pagada; la app se cerró antes del canje
        var coins = (await api.GetProfileAsync()).Coins;

        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);

        Assert.Null(store.Error);
        Assert.Equal(coins + 1000, store.Profile!.Coins);
        Assert.Equal(L.Store_PurchasesRecovered(1), store.Message);
        Assert.Single(purchaser.Finalized);
        Assert.Empty(purchaser.Unfinished);
    }

    /// <summary>The server does not know the products of the game: it would turn them down, and they would never be given.</summary>
    [Fact]
    public async Task What_was_bought_in_the_game_is_not_sent_to_the_server_nor_closed()
    {
        var wire = new Wire();
        var api = await GuestAsync(new ApiClient(backend.CreateDefaultClient(wire), new InMemoryTokenStore()));
        var purchaser = new FakePurchaser();
        var ofTheGame = new[] { Paid("coins_300"), Paid("coins_1000"), Paid("golden_ticket") };
        purchaser.Unfinished.AddRange(ofTheGame);
        purchaser.Unfinished.Add(Paid("braintrain.coins.pack300"));

        wire.Sent.Clear();
        var recovered = await new PurchaseRedeemer(api, purchaser).RecoverUnfinishedAsync();

        Assert.Contains("braintrain.coins.pack300", Assert.Single(wire.Sent));
        Assert.Equal("braintrain.coins.pack300", Assert.Single(recovered).Purchase.ProductId);
        Assert.Equal("braintrain.coins.pack300", Assert.Single(purchaser.Finalized).ProductId);
        Assert.Equal(ofTheGame, purchaser.Unfinished);
    }

    [Fact]
    public async Task CompraYaAcreditada_SoloSeCierraSinAcreditarDosVeces()
    {
        var api = await GuestAsync();
        var purchase = Paid("braintrain.coins.pack300");
        // El servidor ya la acreditó pero la respuesta se perdió: la tienda la sigue mostrando abierta.
        await api.PurchaseAsync(new PurchaseRequest(purchase.Platform, purchase.ProductId, purchase.TransactionId, purchase.Receipt));
        var coins = (await api.GetProfileAsync()).Coins;
        var purchaser = new FakePurchaser();
        purchaser.Unfinished.Add(purchase);

        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);

        Assert.Equal(purchase, Assert.Single(purchaser.Finalized));
        Assert.Empty(purchaser.Unfinished);
        Assert.Equal(coins, store.Profile!.Coins);
    }

    [Fact]
    public async Task PagoPendiente_SeAcreditaRecienCuandoLaTiendaLoConfirma()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser
        {
            NextPurchase = id => new PlatformPurchase(StorePlatforms.Test, "", "") { ProductId = id, IsPending = true }
        };
        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        var coins = store.Profile!.Coins;

        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.coins.pack300"));
        Assert.Equal(L.Store_PurchasePending, store.Message);

        await store.LoadCommand.ExecuteAsync(null); // sigue pendiente: no se toca
        Assert.Equal(coins, store.Profile!.Coins);
        Assert.Empty(purchaser.Finalized);

        // La tienda confirma el pago: la siguiente recuperación lo acredita y lo cierra.
        purchaser.Unfinished.Clear();
        purchaser.Unfinished.Add(Paid("braintrain.coins.pack300"));
        await store.LoadCommand.ExecuteAsync(null);
        Assert.Equal(coins + 300, store.Profile!.Coins);
        Assert.Single(purchaser.Finalized);
    }

    [Fact]
    public async Task CompraAnteriorSinCerrar_SeCanjeaAlIntentarRecomprar()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser();
        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        var lives = store.Profile!.Lives.Current;
        var leftover = Paid("braintrain.lives.pack15");
        purchaser.Unfinished.Add(leftover);
        purchaser.FailWith = PurchaseFailure.AlreadyOwned; // Play: "ya tienes este artículo"

        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.lives.pack15"));

        Assert.Null(store.Error);
        Assert.Contains(leftover, purchaser.Finalized);
        Assert.Equal(lives + 15, store.Profile!.Lives.Current);
    }

    [Fact]
    public async Task SinServidorTrasPagar_LaCompraQuedaAbiertaParaRecuperarla()
    {
        var purchaser = new FakePurchaser();
        var deadApi = new ApiClient(new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, new InMemoryTokenStore());
        var store = new StoreViewModel(deadApi, purchaser, new FakeAds());

        await store.BuyCommand.ExecuteAsync(new StoreProductDto("braintrain.coins.pack300", "Bolsa", "", 0, 300, "$1.99"));

        Assert.Equal(L.Store_PurchaseSavedOffline, store.Error);
        Assert.Empty(purchaser.Finalized);
        Assert.Single(purchaser.Unfinished);
    }

    [Fact]
    public async Task TiendaNativaNoDisponible_SeExplicaSinCobrar()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser { FailWith = PurchaseFailure.StoreUnavailable };
        var store = new StoreViewModel(api, purchaser, new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);

        await store.BuyCommand.ExecuteAsync(store.Products.First());

        Assert.Equal(L.Store_StoreUnavailable, store.Error);
        Assert.Empty(purchaser.Finalized);
    }

    [Fact]
    public async Task CompraPremium_AvisaQueYaEsPremium()
    {
        var api = await GuestAsync();
        var store = new StoreViewModel(api, new FakePurchaser(), new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);

        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.premium.year"));

        Assert.True(store.Profile!.IsPremium);
        Assert.Equal(L.Store_PremiumGranted, store.Message); // antes decía "+0 monedas"
    }

    [Fact]
    public async Task Tienda_MuestraElPrecioLocalYSiNoHayElPriceHint()
    {
        var api = await GuestAsync();
        var purchaser = new FakePurchaser();
        purchaser.LocalPrices["braintrain.lives.refill"] = "RD$ 59.00";
        var store = new StoreViewModel(api, purchaser, new FakeAds());

        await store.LoadCommand.ExecuteAsync(null);

        Assert.Equal("RD$ 59.00", store.Products.First(p => p.ProductId == "braintrain.lives.refill").PriceHint);
        Assert.Equal("$1.99", store.Products.First(p => p.ProductId == "braintrain.coins.pack300").PriceHint);
    }
}

/// <summary>
/// Anuncios (C5, lado app) contra el backend verdadero: el recompensado lleva el id del perfil para
/// SSV, Premium no ve anuncios, el banner de Home y el intersticial al salir de Resultados.
/// </summary>
public class AdsE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<ApiClient> GuestAsync()
    {
        var api = backend.NewApiClient(out _);
        await new OnboardingViewModel(api, new FakeDevice(), new FakeNav()) { DisplayName = "Anuncios" }
            .PlayAsGuestCommand.ExecuteAsync(null);
        return api;
    }

    private static async Task PlayCurrentGameAsync(ApiClient api, GameFlow flow, FakeNav nav)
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

    private static async Task BuyPremiumAsync(ApiClient api)
    {
        var store = new StoreViewModel(api, new FakePurchaser(), new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.premium.month"));
        Assert.True(store.Profile!.IsPremium);
    }

    [Fact]
    public async Task Recompensado_ViajaConElIdDelPerfilParaSsv()
    {
        var api = await GuestAsync();
        await new HomeViewModel(api, new GameFlow(), new FakeNav()).PlayQuickCommand.ExecuteAsync(null); // gasta una vida
        var ads = new FakeAds();
        var store = new StoreViewModel(api, new FakePurchaser(), ads);
        await store.LoadCommand.ExecuteAsync(null);
        Assert.True(store.CanWatchAds);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.Null(store.Error);
        Assert.Equal(store.Profile!.Id.ToString(CultureInfo.InvariantCulture), ads.LastSsvUserId);
        Assert.Equal(L.Store_AdLifeGranted(4), store.Message);
    }

    [Fact]
    public async Task AnuncioCerradoAntesDeTiempo_NoReclamaLaVida()
    {
        var api = await GuestAsync();
        await new HomeViewModel(api, new GameFlow(), new FakeNav()).PlayQuickCommand.ExecuteAsync(null); // gasta una vida
        var ads = new FakeAds { Result = RewardedAdResult.Dismissed };
        var store = new StoreViewModel(api, new FakePurchaser(), ads);
        await store.LoadCommand.ExecuteAsync(null);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.Equal(L.Store_AdDismissed, store.Message);
        Assert.Null(store.AdLivesRemaining); // no se llamó a reward-life

        ads.Result = RewardedAdResult.Unavailable;
        await store.WatchAdForLifeCommand.ExecuteAsync(null);
        Assert.Equal(L.Store_AdUnavailable, store.Error);
    }

    [Fact]
    public async Task ConVidasCompletas_NoSeGastaUnAnuncio()
    {
        var api = await GuestAsync(); // invitado nuevo: 5/5
        var ads = new FakeAds();
        var store = new StoreViewModel(api, new FakePurchaser(), ads);
        await store.LoadCommand.ExecuteAsync(null);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.Equal(0, ads.RewardedShown);
        Assert.Equal(L.Store_LivesFull, store.Message);
    }

    [Fact]
    public async Task Premium_NoVeNingunAnuncio()
    {
        var api = await GuestAsync();
        await BuyPremiumAsync(api);
        var ads = new FakeAds { BannerEnabled = true };

        var store = new StoreViewModel(api, new FakePurchaser(), ads);
        await store.LoadCommand.ExecuteAsync(null);
        Assert.False(store.CanWatchAds);
        await store.WatchAdForLifeCommand.ExecuteAsync(null);
        Assert.Equal(0, ads.RewardedShown);
        Assert.Equal(L.Store_PremiumNoAds, store.Message);

        var home = new HomeViewModel(api, new GameFlow(), new FakeNav(), ads: ads);
        await home.LoadCommand.ExecuteAsync(null);
        Assert.False(home.ShowBanner);

        // Y al salir de Resultados el servicio recibe "no ve anuncios" (nunca intersticial).
        var flow = new GameFlow();
        var nav = new FakeNav();
        await new HomeViewModel(api, flow, nav).PlayQuickCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);
        var results = new ResultsViewModel(flow, nav, ads: ads);
        results.Load();
        await results.GoHomeCommand.ExecuteAsync(null);
        Assert.False(Assert.Single(ads.InterstitialRequests));
    }

    [Fact]
    public async Task BannerEnHome_SoloConUnidadYParaQuienVeAnuncios()
    {
        var api = await GuestAsync();

        var withBanner = new HomeViewModel(api, new GameFlow(), new FakeNav(), ads: new FakeAds { BannerEnabled = true });
        await withBanner.LoadCommand.ExecuteAsync(null);
        Assert.True(withBanner.ShowBanner);

        var noAds = new HomeViewModel(api, new GameFlow(), new FakeNav(), ads: new NoAdsService());
        await noAds.LoadCommand.ExecuteAsync(null);
        Assert.False(noAds.ShowBanner);
    }

    [Fact]
    public async Task Resultados_PidenElIntersticialUnaVezAlSalir_YNuncaTrasElTestInicial()
    {
        var api = await GuestAsync();
        var flow = new GameFlow();
        var nav = new FakeNav();
        var home = new HomeViewModel(api, flow, nav);

        await home.PlayQuickCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);
        var ads = new FakeAds();
        var sfx = new NoopSfxPlayer();
        var results = new ResultsViewModel(flow, nav, sfx: sfx, ads: ads);
        results.Load();
        Assert.NotNull(sfx.LastPlayed); // celebración sonora proporcional
        await results.PlayAgainCommand.ExecuteAsync(null);
        await results.GoHomeCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(ads.InterstitialRequests)); // una sola vez por partida
        Assert.Equal("//home", nav.Routes[^1]);

        await home.PlayCalibrationCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);
        var afterCalibration = new FakeAds();
        var calibrationResults = new ResultsViewModel(flow, nav, ads: afterCalibration);
        calibrationResults.Load();
        await calibrationResults.GoHomeCommand.ExecuteAsync(null);
        Assert.Empty(afterCalibration.InterstitialRequests);
    }
}

/// <summary>
/// Reclamo de la vida por anuncio con Ads:RequireSsv (servidor simulado): mientras AdMob no avisa,
/// el servidor responde 409 ad_not_verified_yet y la app reintenta; si no llega, queda pendiente.
/// </summary>
public class AdRewardRetryTests
{
    private static readonly AdRewardRetry Instant = new(3, TimeSpan.Zero);

    [Fact]
    public void PorDefecto_TresReintentosEnUnosSeisSegundos()
    {
        Assert.Equal(3, AdRewardRetry.Default.Retries);
        Assert.Equal(TimeSpan.FromSeconds(6), AdRewardRetry.Default.Delay * AdRewardRetry.Default.Retries);
    }

    [Fact]
    public async Task MientrasNoLlegaElAvisoSsv_Reintenta()
    {
        var server = new FakeApiServer { NotVerifiedResponses = 2 };
        var store = new StoreViewModel(server.Client(), new FakePurchaser(), new FakeAds(), Instant);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.Equal(3, server.RewardCalls);
        Assert.Null(store.Error);
        Assert.False(store.HasPendingAdReward);
        Assert.Equal(L.Store_AdLifeGranted(4), store.Message);
    }

    [Fact]
    public async Task SiElAvisoNoLlega_QuedaPendienteYSeReclamaSinOtroAnuncio()
    {
        var server = new FakeApiServer { NotVerifiedResponses = 4 }; // intento + 3 reintentos
        var ads = new FakeAds();
        var store = new StoreViewModel(server.Client(), new FakePurchaser(), ads, Instant);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);
        Assert.Equal(4, server.RewardCalls);
        Assert.True(store.HasPendingAdReward);
        Assert.Equal(L.Store_AdPendingReward, store.Message);

        await store.ClaimPendingAdRewardCommand.ExecuteAsync(null); // el aviso ya llegó
        Assert.Equal(5, server.RewardCalls);
        Assert.False(store.HasPendingAdReward);
        Assert.Equal(L.Store_AdLifeGranted(4), store.Message);
        Assert.Equal(1, ads.RewardedShown);
    }

    [Fact]
    public async Task SinRedTrasVerElAnuncio_LaRecompensaQuedaPendiente()
    {
        var server = new FakeApiServer { RewardOffline = true };
        var store = new StoreViewModel(server.Client(), new FakePurchaser(), new FakeAds(), Instant);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.True(store.HasPendingAdReward);
        Assert.Equal(L.Common_Offline, store.Error);
    }

    [Fact]
    public async Task OtroError409_NoSeReintenta()
    {
        var server = new FakeApiServer { RewardProblem = (409, "lives_full") };
        var store = new StoreViewModel(server.Client(), new FakePurchaser(), new FakeAds(), Instant);

        await store.WatchAdForLifeCommand.ExecuteAsync(null);

        Assert.Equal(1, server.RewardCalls);
        Assert.False(store.HasPendingAdReward);
        Assert.Equal("Ya tienes las vidas completas.", store.Error);
    }
}

/// <summary>Frecuencia de intersticiales y robustez de la base de los servicios de anuncios.</summary>
public class AdServiceBaseTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RecordingAds(InterstitialPolicy policy, TimeProvider clock) : AdServiceBase(policy, clock)
    {
        public bool Loaded { get; set; } = true;
        public bool Throw { get; set; }
        public int Shown { get; private set; }
        public int Prepared { get; private set; }
        public string? RewardedFor { get; private set; }
        public override bool BannerEnabled => true;
        public override bool RewardedEnabled => true;
        protected override bool InterstitialEnabled => true;

        protected override Task<RewardedAdResult> PresentRewardedAsync(string ssvUserId, CancellationToken ct)
        {
            if (Throw) throw new InvalidOperationException("SDK caído");
            RewardedFor = ssvUserId;
            return Task.FromResult(RewardedAdResult.Earned);
        }

        protected override Task<bool> PresentInterstitialAsync(CancellationToken ct)
        {
            if (Throw) throw new InvalidOperationException("SDK caído");
            if (!Loaded) return Task.FromResult(false);
            Shown++;
            return Task.FromResult(true);
        }

        protected override void PrepareInterstitial() => Prepared++;

        protected override Task<RewardedAdResult> PresentVideoAsync(AdAudience audience, Action showing, Action earned, CancellationToken hurry) =>
            throw new InvalidOperationException("the videos of the game have their own tests");
    }

    [Fact]
    public async Task Intersticial_CadaNPartidas_CargandoUnaPartidaAntes()
    {
        var ads = new RecordingAds(new InterstitialPolicy(3, TimeSpan.Zero), new ManualClock());

        for (var game = 1; game <= 6; game++)
            await ads.ShowInterstitialIfDueAsync(userSeesAds: true);

        Assert.Equal(2, ads.Shown);    // partidas 3 y 6
        Assert.Equal(2, ads.Prepared); // partidas 2 y 5
        Assert.Equal(0, ads.GamesSinceInterstitial);
    }

    [Fact]
    public async Task Intersticial_NuncaParaQuienNoVeAnuncios()
    {
        var ads = new RecordingAds(new InterstitialPolicy(1, TimeSpan.Zero), new ManualClock());

        for (var game = 0; game < 10; game++)
            await ads.ShowInterstitialIfDueAsync(userSeesAds: false);

        Assert.Equal(0, ads.Shown);
        Assert.Equal(0, ads.GamesSinceInterstitial);
    }

    [Fact]
    public async Task Intersticial_RespetaElTiempoMinimoEntreAnuncios()
    {
        var clock = new ManualClock();
        var ads = new RecordingAds(new InterstitialPolicy(1, TimeSpan.FromMinutes(3)), clock);

        await ads.ShowInterstitialIfDueAsync(true);
        await ads.ShowInterstitialIfDueAsync(true); // partida corta: todavía no
        Assert.Equal(1, ads.Shown);

        clock.Now += TimeSpan.FromMinutes(3);
        await ads.ShowInterstitialIfDueAsync(true);
        Assert.Equal(2, ads.Shown);
    }

    [Fact]
    public async Task Intersticial_SiNoEstabaCargado_SeIntentaEnLaSiguientePartida()
    {
        var ads = new RecordingAds(new InterstitialPolicy(2, TimeSpan.Zero), new ManualClock()) { Loaded = false };

        await ads.ShowInterstitialIfDueAsync(true);
        await ads.ShowInterstitialIfDueAsync(true);
        Assert.Equal(0, ads.Shown);
        Assert.Equal(2, ads.Prepared); // antes de tocar y tras fallar

        ads.Loaded = true;
        await ads.ShowInterstitialIfDueAsync(true);
        Assert.Equal(1, ads.Shown);
    }

    [Fact]
    public async Task FallosDelSdk_NoRompenNiLaTiendaNiLaNavegacion()
    {
        var ads = new RecordingAds(new InterstitialPolicy(1, TimeSpan.Zero), new ManualClock()) { Throw = true };

        await ads.ShowInterstitialIfDueAsync(true); // no lanza
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowRewardedAdAsync("42"));
    }

    [Fact]
    public async Task Recompensado_SinUsuarioParaSsv_NoSeMuestra()
    {
        var ads = new RecordingAds(InterstitialPolicy.Default, new ManualClock());

        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowRewardedAdAsync(" "));
        Assert.Equal(RewardedAdResult.Earned, await ads.ShowRewardedAdAsync("42"));
        Assert.Equal("42", ads.RewardedFor);
    }

    [Fact]
    public async Task SinAnuncios_TodoApagado()
    {
        var ads = new NoAdsService();

        Assert.False(ads.BannerEnabled);
        Assert.False(ads.RewardedEnabled);
        Assert.Equal(RewardedAdResult.Unavailable, await ads.ShowRewardedAdAsync("42"));
        await ads.ShowInterstitialIfDueAsync(true);
    }
}

/// <summary>URL base de la API fijada al compilar (propiedad MSBuild ApiBaseUrl, C8).</summary>
public class AppConfigTests
{
    [Theory]
    [InlineData("https://api.midominio.com", "https://api.midominio.com/")]
    [InlineData("https://api.midominio.com/", "https://api.midominio.com/")]
    [InlineData("https://midominio.com/braintrain", "https://midominio.com/braintrain/")]
    [InlineData(" http://10.0.2.2:5116/ ", "http://10.0.2.2:5116/")]
    [InlineData("https://api.midominio.com/?x=1#y", "https://api.midominio.com/")]
    public void UrlBase_SeNormalizaConBarraFinal(string raw, string expected) =>
        Assert.Equal(expected, ApiEndpoint.NormalizeBaseUrl(raw).ToString());

    [Fact]
    public void UrlBaseConRuta_ConservaLaRutaAlCombinar() =>
        Assert.Equal("https://midominio.com/braintrain/api/v1/me",
            new Uri(ApiEndpoint.NormalizeBaseUrl("https://midominio.com/braintrain"), "api/v1/me").ToString());

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("api.midominio.com")]
    [InlineData("ftp://midominio.com/")]
    [InlineData("file:///c:/braintrain")]
    public void UrlBaseInvalida_FallaAlArrancar(string? raw) =>
        Assert.Throws<ArgumentException>(() => ApiEndpoint.NormalizeBaseUrl(raw));
}

/// <summary>
/// API simulada en memoria (HttpMessageHandler) para lo que el backend de este repositorio aún no
/// hace o no conviene depender: SSV de anuncios y un pack de práctica fijo.
/// </summary>
public sealed class FakeApiServer : HttpMessageHandler
{
    public const int PracticeCorrectChoiceId = 2;

    /// <summary>Cuántas veces responde reward-life con 409 ad_not_verified_yet antes de acreditar.</summary>
    public int NotVerifiedResponses { get; init; }

    /// <summary>reward-life responde siempre este problema (otro error del servidor).</summary>
    public (int Status, string Title)? RewardProblem { get; init; }

    /// <summary>reward-life falla por red.</summary>
    public bool RewardOffline { get; init; }

    public int RewardCalls { get; private set; }

    /// <summary>Código con el que responde POST /api/v1/me/devices (204 = token guardado).</summary>
    public HttpStatusCode DevicesStatus { get; set; } = HttpStatusCode.NoContent;

    private readonly List<DeviceTokenRequest> _deviceRegistrations = [];

    /// <summary>Tokens push que la app mandó a POST /api/v1/me/devices, en orden.</summary>
    public IReadOnlyList<DeviceTokenRequest> DeviceRegistrations
    {
        get { lock (_deviceRegistrations) return _deviceRegistrations.ToList(); }
    }

    public static ProfileDto Profile { get; } = new(
        42, "Ana", "fox", true, null, 120, 2, 20, 100, 50,
        new LivesDto(4, 5, 900), new StreakDto(1, 1, true), 120, new TotalsDto(14, 9, 2, 0, 1),
        false, null, true, 1, "Bronce", true);

    public ApiClient Client() =>
        new(new HttpClient(this) { BaseAddress = new Uri("http://api.test/") }, new InMemoryTokenStore());

    /// <summary>Cliente con sesión iniciada (tokens guardados, como al reabrir la app).</summary>
    public async Task<ApiClient> LoggedClientAsync()
    {
        var tokens = new InMemoryTokenStore();
        await tokens.SaveAsync("access-de-prueba", "refresh-de-prueba");
        var api = new ApiClient(new HttpClient(this) { BaseAddress = new Uri("http://api.test/") }, tokens);
        await api.InitializeAsync();
        return api;
    }

    /// <summary>Espera (hasta 5 s) a que la app haya registrado <paramref name="count"/> tokens push.</summary>
    public async Task<IReadOnlyList<DeviceTokenRequest>> WaitForDeviceRegistrationsAsync(int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DeviceRegistrations.Count < count && DateTime.UtcNow < deadline)
            await Task.Delay(20);
        return DeviceRegistrations;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        switch (path)
        {
            case "/api/v1/me":
                return Respond(HttpStatusCode.OK, Profile);
            case "/api/v1/me/devices":
                if (DevicesStatus != HttpStatusCode.NoContent)
                    return Respond(DevicesStatus, new { title = "error", detail = "No se pudo guardar el token." });
                var device = request.Content!.ReadFromJsonAsync<DeviceTokenRequest>(ApiClient.Json, cancellationToken)
                    .GetAwaiter().GetResult()!;
                lock (_deviceRegistrations) _deviceRegistrations.Add(device);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            case "/api/v1/ads/reward-life":
                RewardCalls++;
                if (RewardOffline)
                    throw new HttpRequestException("sin red");
                if (RewardProblem is { } problem)
                    return Respond((HttpStatusCode)problem.Status,
                        new { title = problem.Title, detail = "Ya tienes las vidas completas." });
                if (RewardCalls <= NotVerifiedResponses)
                    return Respond(HttpStatusCode.Conflict,
                        new { title = "ad_not_verified_yet", detail = "Estamos verificando tu anuncio." });
                return Respond(HttpStatusCode.OK,
                    new AdRewardResponse(new LivesDto(5, 5, 0), 4, Profile with { Lives = new LivesDto(5, 5, 0) }));
            case "/api/v1/practice/pack":
                // JSON tal cual lo manda el servidor (independiente de los constructores de los DTO).
                return Respond(HttpStatusCode.OK, new
                {
                    generatedAtUtc = DateTime.UtcNow,
                    availableCount = 1,
                    questions = new[]
                    {
                        new
                        {
                            id = 7, categoryId = 1, type = "trick", difficulty = 1,
                            text = "¿Cuántos meses tienen 28 días?", imageUrl = (string?)null,
                            choices = new[]
                            {
                                new { id = 1, text = "Uno" },
                                new { id = PracticeCorrectChoiceId, text = "Todos" },
                                new { id = 3, text = "Ninguno" }
                            },
                            correctChoiceId = PracticeCorrectChoiceId,
                            explanation = "Todos los meses tienen al menos 28 días.",
                            funFact = (string?)null
                        }
                    }
                });
            default:
                return Respond(HttpStatusCode.NotFound, new { title = "not_found" });
        }
    }

    private static Task<HttpResponseMessage> Respond<T>(HttpStatusCode status, T body) =>
        Task.FromResult(new HttpResponseMessage(status)
        {
            Content = JsonContent.Create(body, options: ApiClient.Json)
        });
}
