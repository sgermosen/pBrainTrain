using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Core.Tests;

/// <summary>E2E de duelos, misiones, avatares, calibración y compartir contra el backend real.</summary>
public class SocialE2ETests : IClassFixture<BackendFixture>
{
    private readonly BackendFixture _backend;

    public SocialE2ETests(BackendFixture backend) => _backend = backend;

    private async Task<(ApiClient Api, FakeNav Nav)> LoggedGuestAsync(string name = "Testi")
    {
        var api = _backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }
            .PlayAsGuestCommand.ExecuteAsync(null);
        return (api, nav);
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
    }

    [Fact]
    public async Task Duelo_CrearJugarYCompartirCodigo()
    {
        var (api1, nav1) = await LoggedGuestAsync("Reta");
        var flow1 = new GameFlow();
        var share = new NoopShareService();
        var duels1 = new DuelsViewModel(api1, flow1, nav1, share);

        await duels1.CreateCommand.ExecuteAsync(null);
        Assert.Null(duels1.Error);
        Assert.Contains("quiz", nav1.Routes);

        // There is no code to share until the challenger has played.
        await duels1.LoadCommand.ExecuteAsync(null);
        await duels1.ShareCodeCommand.ExecuteAsync(duels1.Duels.Single());
        Assert.Null(share.LastShared);
        await PlayCurrentGameAsync(api1, flow1, nav1);

        await duels1.LoadCommand.ExecuteAsync(null);
        var waiting = duels1.Duels.First();
        await duels1.ShareCodeCommand.ExecuteAsync(waiting);
        Assert.NotNull(waiting.Code);
        Assert.Contains(waiting.Code, share.LastShared);

        // El rival se une por código y juega.
        var (api2, nav2) = await LoggedGuestAsync("Rival");
        var flow2 = new GameFlow();
        var duels2 = new DuelsViewModel(api2, flow2, nav2, new NoopShareService()) { JoinCode = waiting.Code };
        await duels2.JoinCommand.ExecuteAsync(null);
        Assert.Null(duels2.Error);
        await PlayCurrentGameAsync(api2, flow2, nav2);

        await duels2.LoadCommand.ExecuteAsync(null);
        var done = duels2.Duels.First();
        Assert.Equal("Complete", done.Status);
        Assert.NotNull(done.MyScore);
        Assert.NotNull(done.TheirScore);
    }

    [Fact]
    public async Task Misiones_SeVenEnHome_YSeReclamanAlCompletarse()
    {
        var (api, nav) = await LoggedGuestAsync();
        var flow = new GameFlow();
        var home = new HomeViewModel(api, flow, nav);
        await home.LoadCommand.ExecuteAsync(null);
        Assert.Equal(3, home.Quests.Count);

        // Grind universal: completa las 6 condiciones posibles.
        for (var i = 0; i < 3; i++)
        {
            await home.PlayQuickCommand.ExecuteAsync(null);
            await PlayCurrentGameAsync(api, flow, nav); // primera opción: no garantiza perfectas…
        }
        // …así que asegura lo que no depende del azar:
        await home.PlayDailyCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);
        await api.SubmitMinigameAsync("math_sprint", 30, 60_000); // 60 XP y cuenta minijuego
        await api.SubmitMinigameAsync("word_search", 10, 60_000);
        await api.CompleteFocusAsync("calm", 300);

        await home.LoadCommand.ExecuteAsync(null);
        foreach (var q in home.Quests.Where(q => q.Completed && !q.Claimed).ToList())
        {
            await home.ClaimQuestCommand.ExecuteAsync(q);
            Assert.Null(home.Error);
        }
        Assert.Contains(home.Quests, q => q.Claimed);
        Assert.NotNull(home.QuestMessage);
    }

    [Fact]
    public async Task Calibracion_DesdeHome_YRadarEnPerfil()
    {
        var (api, nav) = await LoggedGuestAsync();
        var flow = new GameFlow();
        var home = new HomeViewModel(api, flow, nav);
        await home.LoadCommand.ExecuteAsync(null);
        Assert.True(home.NeedsCalibration);

        await home.PlayCalibrationCommand.ExecuteAsync(null);
        Assert.Equal(10, flow.CurrentGame!.Questions.Count);
        await PlayCurrentGameAsync(api, flow, nav);

        var profile = new ProfileViewModel(api, nav);
        await profile.LoadCommand.ExecuteAsync(null);
        Assert.True(profile.Profile!.Calibrated);
        Assert.Equal(6, profile.Skills.Count);
        Assert.True(profile.Skills.Sum(s => s.Answered) >= 10);
        Assert.Equal(16, profile.AvatarShop.Count);

        await home.LoadCommand.ExecuteAsync(null);
        Assert.False(home.NeedsCalibration);
    }

    [Fact]
    public async Task Avatares_CompraPremiumDesdeElPerfil()
    {
        var (api, nav) = await LoggedGuestAsync();
        // Monedas vía compra sandbox.
        var store = new StoreViewModel(api, new FakePurchaser(), new FakeAds());
        await store.LoadCommand.ExecuteAsync(null);
        await store.BuyCommand.ExecuteAsync(store.Products.First(p => p.ProductId == "braintrain.coins.pack300"));

        var profile = new ProfileViewModel(api, nav);
        await profile.LoadCommand.ExecuteAsync(null);
        var unicorn = profile.AvatarShop.First(a => a.Code == "unicorn");
        await profile.BuyAvatarCommand.ExecuteAsync(unicorn);

        Assert.Null(profile.Error);
        Assert.Equal("unicorn", profile.Profile!.AvatarCode);
        Assert.True(profile.AvatarShop.First(a => a.Code == "unicorn").Owned);
    }

    [Fact]
    public async Task Compartir_ResultadoEstiloWordle()
    {
        var (api, nav) = await LoggedGuestAsync();
        var flow = new GameFlow();
        var home = new HomeViewModel(api, flow, nav);
        await home.PlayDailyCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);

        var share = new NoopShareService();
        var results = new ResultsViewModel(flow, nav, share);
        results.Load();
        await results.ShareCommand.ExecuteAsync(null);

        Assert.NotNull(share.LastShared);
        Assert.Contains("BrainTrain", share.LastShared);
        Assert.Contains("reto diario", share.LastShared);
        Assert.True(share.LastShared!.Contains("🟩") || share.LastShared.Contains("🟥"));
    }

    [Fact]
    public async Task Practica_DescargaPack_YFuncionaOfflineConCache()
    {
        // A3: el repaso solo trae preguntas de partidas ya completadas, así que primero se juega una.
        var (api, nav) = await LoggedGuestAsync();
        var flow = new GameFlow();
        await new HomeViewModel(api, flow, nav).PlayQuickCommand.ExecuteAsync(null);
        await PlayCurrentGameAsync(api, flow, nav);
        var prefs = new InMemoryPreferences();

        // Con conexión: descarga el pack y responde con feedback instantáneo.
        var vm = new PracticeViewModel(api, prefs);
        await vm.LoadAsync();
        Assert.False(vm.IsOffline);
        Assert.NotEmpty(vm.Choices);

        var any = vm.Choices[0];
        vm.AnswerCommand.Execute(any);
        Assert.True(vm.Answered);
        Assert.False(string.IsNullOrEmpty(vm.Explanation)); // la lógica, siempre
        Assert.Equal(1, vm.TotalCount);
        vm.NextQuestionCommand.Execute(null);
        Assert.False(vm.Answered);

        // "Sin conexión": un ApiClient roto usa el pack cacheado en preferencias.
        var deadApi = new ApiClient(
            new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9") }, new InMemoryTokenStore());
        var offline = new PracticeViewModel(deadApi, prefs);
        await offline.LoadAsync();
        Assert.True(offline.IsOffline);
        Assert.NotEmpty(offline.Choices);
    }

    [Fact]
    public async Task PackDePractica_SonLasPreguntasDeLaPartida_ConRespuestasYExplicaciones()
    {
        // A3: antes el pack traía 20 preguntas cualesquiera del banco; ahora son exactamente las que el
        // jugador vio en sus partidas completadas (con la respuesta que ya se le reveló).
        var (api, nav) = await LoggedGuestAsync();
        var flow = new GameFlow();
        await new HomeViewModel(api, flow, nav).PlayQuickCommand.ExecuteAsync(null);
        var served = flow.CurrentGame!.Questions.Select(q => q.Id).ToHashSet();
        await PlayCurrentGameAsync(api, flow, nav);

        var pack = await api.GetPracticePackAsync(20);
        Assert.Equal(served.Count, pack.AvailableCount);
        Assert.Equal(served, pack.Questions.Select(q => q.Id).ToHashSet());
        Assert.All(pack.Questions, q =>
        {
            Assert.Contains(q.Choices, c => c.Id == q.CorrectChoiceId);
            Assert.False(string.IsNullOrEmpty(q.Explanation));
            // Si trae imagen, viaja con su URL relativa a la API (como en el quiz).
            Assert.True(q.ImageUrl is null || ApiClient.IsRelativeApiPath(q.ImageUrl));
        });
    }

    [Fact]
    public async Task Liga_apareceEnElPerfil()
    {
        var (api, _) = await LoggedGuestAsync();
        var profile = await api.GetProfileAsync();
        Assert.Equal(0, profile.LeagueTier);
        Assert.Equal("Bronce", profile.LeagueName);
    }
}
