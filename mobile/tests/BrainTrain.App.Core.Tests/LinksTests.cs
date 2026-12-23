using BrainTrain.App.Core;
using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Core.Tests;

/// <summary>Enlaces braintrain://duel/{CODE} (C9): solo se aceptan códigos con la forma de los del servidor.</summary>
public class DeepLinkTests
{
    [Theory]
    [InlineData("braintrain://duel/K3PXQ7", "K3PXQ7")]
    [InlineData("braintrain://duel/k3pxq7", "K3PXQ7")]
    [InlineData("BrainTrain://DUEL/K3PXQ7", "K3PXQ7")]
    [InlineData("braintrain://duel/K3PXQ7/", "K3PXQ7")]
    [InlineData("braintrain://duel/K3PXQ7?ref=whatsapp", "K3PXQ7")]
    [InlineData("  braintrain://duel/ABC234  ", "ABC234")]
    public void EnlaceDeDuelo_DaElCodigoEnMayusculas(string link, string expected)
    {
        Assert.True(DeepLinks.TryParseDuelCode(link, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("braintrain://duel")]
    [InlineData("braintrain://duel/")]
    [InlineData("braintrain://duel/K3PXQ")]         // corto
    [InlineData("braintrain://duel/K3PXQ77")]       // largo
    [InlineData("braintrain://duel/K3PX0O")]        // 0 y O no existen en los códigos del servidor
    [InlineData("braintrain://duel/K3P%20XQ")]
    [InlineData("braintrain://duel/K3PXQ7/extra")]
    [InlineData("braintrain://duel/%3Cscript%3E")]
    [InlineData("braintrain://store/K3PXQ7")]
    [InlineData("otraapp://duel/K3PXQ7")]
    [InlineData("https://api.midominio.com/d/K3PXQ7")]
    [InlineData("no es un enlace")]
    public void EnlaceQueNoEsDeDuelo_SeRechaza(string? link)
    {
        Assert.False(DeepLinks.TryParseDuelCode(link, out var code));
        Assert.Null(code);
    }

    [Fact]
    public void EnlaceGenerado_SeLeeDeVuelta()
    {
        Assert.Equal("braintrain://duel/ABC234", DeepLinks.DuelLink("ABC234"));
        Assert.True(DeepLinks.TryParseDuelCode(DeepLinks.DuelLink("ABC234"), out var code));
        Assert.Equal("ABC234", code);
    }
}

/// <summary>El código de un enlace espera a la pantalla de Duelos, que se abre una sola vez por enlace.</summary>
public class DuelInviteInboxTests
{
    [Fact]
    public void EnlaceInvalido_NoDejaNadaPendiente()
    {
        var inbox = new DuelInviteInbox();
        Assert.False(inbox.Offer("https://otra.app/duel/K3PXQ7"));
        Assert.Null(inbox.PendingCode);
        Assert.False(inbox.TryClaimRoute());
        Assert.Null(inbox.Take());
    }

    [Fact]
    public void EnlaceValido_AbreDuelosUnaSolaVez_YDuelosTomaElCodigo()
    {
        var inbox = new DuelInviteInbox();
        Assert.True(inbox.Offer("braintrain://duel/k3pxq7"));
        Assert.Equal("K3PXQ7", inbox.PendingCode);

        Assert.True(inbox.TryClaimRoute());   // p. ej. el enlace en caliente abre Duelos…
        Assert.False(inbox.TryClaimRoute());  // …y Home, que aparece en el camino, no la abre otra vez

        Assert.Equal("K3PXQ7", inbox.Take());
        Assert.Null(inbox.PendingCode);
        Assert.Null(inbox.Take());
        Assert.False(inbox.TryClaimRoute());
    }

    [Fact]
    public void SiNoSePudoAbrirDuelos_ElCodigoSigueYHomeLoReintenta()
    {
        var inbox = new DuelInviteInbox();
        inbox.Offer("braintrain://duel/K3PXQ7");
        Assert.True(inbox.TryClaimRoute());

        inbox.ReleaseRoute();

        Assert.True(inbox.TryClaimRoute());
        Assert.Equal("K3PXQ7", inbox.Take());
    }

    [Fact]
    public void EnlaceNuevo_ReemplazaAlAnterior_YVuelveAPedirDuelos()
    {
        var inbox = new DuelInviteInbox();
        inbox.Offer("braintrain://duel/K3PXQ7");
        Assert.True(inbox.TryClaimRoute());

        Assert.True(inbox.Offer("braintrain://duel/ABC234"));

        Assert.True(inbox.TryClaimRoute());
        Assert.Equal("ABC234", inbox.Take());
    }
}

/// <summary>Enlaces que acompañan lo compartido: página del duelo en la API y ficha de la tienda (StoreUrl).</summary>
public class ShareLinksTests
{
    [Theory]
    [InlineData("https://api.midominio.com", "https://api.midominio.com/d/K3PXQ7")]
    [InlineData("https://api.midominio.com/", "https://api.midominio.com/d/K3PXQ7")]
    [InlineData("https://midominio.com/braintrain", "https://midominio.com/braintrain/d/K3PXQ7")]
    [InlineData("http://10.0.2.2:5116/", "http://10.0.2.2:5116/d/K3PXQ7")]
    public void PaginaDelDuelo_CuelgaDeLaUrlDeLaApi(string apiBase, string expected) =>
        Assert.Equal(expected, new ShareLinks(new Uri(apiBase)).DuelPage("k3pxq7").AbsoluteUri);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("play.google.com/store/apps/details?id=com.sgrysoft.braintrain")]
    [InlineData("ftp://midominio.com/app")]
    public void SinStoreUrlValida_NoHayEnlaceDeTienda(string? storeUrl) =>
        Assert.Null(new ShareLinks(new Uri("https://api.midominio.com/"), storeUrl).StoreUrl);

    [Fact]
    public void ConStoreUrl_ElEnlaceDeTiendaQuedaTalCual()
    {
        const string play = "https://play.google.com/store/apps/details?id=com.sgrysoft.braintrain";
        Assert.Equal(play, new ShareLinks(new Uri("https://api.midominio.com/"), play).StoreUrl!.AbsoluteUri);
    }
}

/// <summary>Compartir el resultado: el enlace de la tienda va en su propia línea solo si la app lo tiene.</summary>
public class ResultsShareTests
{
    private const string Play = "https://play.google.com/store/apps/details?id=com.sgrysoft.braintrain";

    private static GameFlow FinishedGame(string mode) => new()
    {
        Mode = mode,
        CurrentGame = new StartGameResponse(Guid.NewGuid(),
            [new QuestionDto(1, 1, "trick", 1, "¿Cuántos meses tienen 28 días?", null, [new ChoiceDto(1, "Uno"), new ChoiceDto(2, "Todos")])],
            new LivesDto(4, 5, 0)),
        LastResult = new GameResultDto(1, 2, 10, 2, false, false, 2, new StreakDto(1, 1, true), [],
            [new AnswerResultDto(1, 2, true, "Todos tienen al menos 28.", null), new AnswerResultDto(2, 1, false, "…", null)],
            FakeApiServer.Profile)
    };

    [Fact]
    public async Task ConStoreUrl_ElResultadoCompartidoTerminaConElEnlace()
    {
        var share = new NoopShareService();
        var vm = new ResultsViewModel(FinishedGame(GameModes.Daily), new FakeNav(), share,
            links: new ShareLinks(new Uri("https://api.midominio.com/"), Play));
        vm.Load();

        await vm.ShareCommand.ExecuteAsync(null);

        var lines = share.LastShared!.Split('\n');
        Assert.Equal(Play, lines[^1]);
        Assert.Contains("1/2", lines[0]);
        Assert.Contains("🟩🟥", share.LastShared);
        Assert.Equal(L.Results_ShareText(1, 2, true, "🟩🟥", new Uri(Play)), share.LastShared);
    }

    [Fact]
    public async Task SinStoreUrl_SeComparteSinEnlace()
    {
        var share = new NoopShareService();
        var vm = new ResultsViewModel(FinishedGame(GameModes.Quick), new FakeNav(), share,
            links: new ShareLinks(new Uri("https://api.midominio.com/")));
        vm.Load();

        await vm.ShareCommand.ExecuteAsync(null);

        Assert.DoesNotContain("http", share.LastShared);
        Assert.Equal(L.Results_ShareText(1, 2, false, "🟩🟥", null), share.LastShared);
    }
}

/// <summary>Duelos por enlace contra el backend real: compartir la página del duelo y unirse desde el enlace.</summary>
public class DuelLinkE2ETests(BackendFixture backend) : IClassFixture<BackendFixture>
{
    private async Task<(ApiClient Api, FakeNav Nav)> LoggedGuestAsync(string name)
    {
        var api = backend.NewApiClient(out _);
        var nav = new FakeNav();
        await new OnboardingViewModel(api, new FakeDevice(), nav) { DisplayName = name }
            .PlayAsGuestCommand.ExecuteAsync(null);
        return (api, nav);
    }

    private static async Task PlayAsync(ApiClient api, GameFlow flow, FakeNav nav)
    {
        using var quiz = new QuizViewModel(api, flow, nav);
        quiz.Start();
        for (var i = 0; i < flow.CurrentGame!.Questions.Count; i++)
        {
            quiz.SelectChoiceCommand.Execute(quiz.Choices[0]);
            await quiz.ConfirmCommand.ExecuteAsync(null);
        }
    }

    [Fact]
    public async Task Duelo_SeComparteConLaPaginaDelDuelo_YElEnlaceLoCargaEnDuelos()
    {
        // El retador crea el duelo, lo juega y comparte la invitación.
        var (api1, nav1) = await LoggedGuestAsync("Reta");
        var flow1 = new GameFlow();
        var share = new NoopShareService();
        var duels1 = new DuelsViewModel(api1, flow1, nav1, share);
        await duels1.CreateCommand.ExecuteAsync(null);
        await PlayAsync(api1, flow1, nav1);
        await duels1.LoadCommand.ExecuteAsync(null);
        var waiting = duels1.Duels.First(d => d.Status == "WaitingOpponent");
        await duels1.ShareCodeCommand.ExecuteAsync(waiting);
        Assert.NotNull(waiting.Code);

        // {ApiBaseUrl}d/{CODE} on its own line (chat apps turn it into a link).
        Assert.EndsWith($"\nhttp://localhost/d/{waiting.Code}", share.LastShared);
        Assert.Contains(waiting.Code, share.LastShared);
        // El código real del servidor cabe en el enlace braintrain://duel/{CODE} que abre la app.
        Assert.True(DeepLinks.TryParseDuelCode(DeepLinks.DuelLink(waiting.Code), out var parsed));
        Assert.Equal(waiting.Code, parsed);

        // El rival abre el enlace: Duelos aparece con el código cargado y se une con «Unirme».
        var invites = new DuelInviteInbox();
        Assert.True(invites.Offer(DeepLinks.DuelLink(waiting.Code.ToLowerInvariant())));
        var (api2, nav2) = await LoggedGuestAsync("Rival");
        var flow2 = new GameFlow();
        var duels2 = new DuelsViewModel(api2, flow2, nav2, new NoopShareService(), invites: invites);
        await duels2.LoadCommand.ExecuteAsync(null);

        Assert.Equal(waiting.Code, duels2.JoinCode);
        Assert.Equal(L.Duels_InviteLoaded(waiting.Code), duels2.InviteMessage);
        Assert.Null(invites.PendingCode);
        Assert.DoesNotContain("quiz", nav2.Routes); // no se une solo: unirse gasta una vida

        await duels2.JoinCommand.ExecuteAsync(null);
        Assert.Null(duels2.Error);
        Assert.Null(duels2.InviteMessage);
        await PlayAsync(api2, flow2, nav2);
        await duels2.LoadCommand.ExecuteAsync(null);
        Assert.Equal("Complete", duels2.Duels.First(d => d.Code == waiting.Code).Status);
    }

    [Fact]
    public async Task Duelo_EnlaceConDuelosAbierta_CargaElCodigoAhiMismo()
    {
        var (api, nav) = await LoggedGuestAsync("Abierta");
        var invites = new DuelInviteInbox();
        var duels = new DuelsViewModel(api, new GameFlow(), nav, new NoopShareService(), invites: invites);
        await duels.LoadCommand.ExecuteAsync(null);
        Assert.False(duels.ApplyPendingInvite()); // sin enlace no cambia nada
        Assert.Equal("", duels.JoinCode);

        invites.Offer("braintrain://duel/ABC234");

        Assert.True(duels.ApplyPendingInvite());
        Assert.Equal("ABC234", duels.JoinCode);
        Assert.NotNull(duels.InviteMessage);
    }
}
