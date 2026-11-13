using System.Net;
using BrainTrain.Api;
using BrainTrain.Api.Services;

namespace BrainTrain.Tests;

/// <summary>B6: página del enlace de duelo compartido /d/{code}.</summary>
public class DuelLinkTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DuelLinkTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task AbreLaAppConElCodigo_YSinTiendasConfiguradasNoLasMuestra()
    {
        var resp = await _factory.CreateClient().GetAsync("/d/abc234");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/html", resp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", resp.Content.Headers.ContentType?.CharSet);

        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("href=\"braintrain://duel/ABC234\"", html);
        Assert.Contains(">ABC234<", html);
        Assert.Contains("Abrir en BrainTrain", html);
        Assert.DoesNotContain("Google Play", html);
        Assert.DoesNotContain("App Store", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("noindex", html);

        Assert.Contains("default-src 'none'", resp.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("noindex", resp.Headers.GetValues("X-Robots-Tag").Single());
    }

    [Fact]
    public async Task ConElCodigoDeUnDueloReal_Funciona()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        var duel = await (await client.PostJson("/api/v1/duels", new DuelCreateRequest(false))).ReadAs<DuelStartResponse>();

        var html = await _factory.CreateClient().GetStringAsync($"/d/{duel.Duel.Code}");
        Assert.Contains($"braintrain://duel/{duel.Duel.Code}", html);
    }

    [Theory]
    [InlineData("/d/%3Cscript%3E")]
    [InlineData("/d/ABC")]
    [InlineData("/d/ABCDEFGHJKMNP")]
    [InlineData("/d/K3PXQ0")] // el 0 no está en el alfabeto
    public async Task CodigoInvalido_Responde404_SinReflejarlo(string url)
    {
        var resp = await _factory.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("Enlace de duelo no válido", html);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("braintrain://", html);
    }

    [Fact]
    public async Task ConAcceptLanguage_SaleEnEseIdioma()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        var html = await client.GetStringAsync("/d/K3PXQ7");
        Assert.Contains("Open in BrainTrain", html);
        Assert.Contains("lang=\"en\"", html);
    }

    [Theory]
    [InlineData("k3pxq7", "K3PXQ7")]
    [InlineData(" K3PXQ7 ", "K3PXQ7")]
    [InlineData("K3P", null)]
    [InlineData("K3PXQ7-1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizaElCodigo(string? code, string? expected) =>
        Assert.Equal(expected, DuelLinkPage.NormalizeCode(code));

    [Theory]
    [InlineData("https://play.google.com/store/apps/details?id=x", true)]
    [InlineData("http://example.com/app", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("braintrain://duel/X", false)]
    [InlineData("/relativa", false)]
    [InlineData("", false)]
    public void SoloEnlacesHttpALasTiendas(string url, bool shown) =>
        Assert.Equal(shown, DuelLinkPage.SafeStoreUrl(url) is not null);
}

/// <summary>B6: con App:PlayStoreUrl y App:AppStoreUrl configurados, la página enlaza a las tiendas.</summary>
public class DuelLinkStoresTests : IClassFixture<DuelLinkStoresTests.StoresFactory>
{
    public sealed class StoresFactory : ApiFactory
    {
        protected override Dictionary<string, string?> ExtraSettings => new()
        {
            ["App:PlayStoreUrl"] = "https://play.google.com/store/apps/details?id=com.sgrysoft.braintrain&hl=es",
            ["App:AppStoreUrl"] = "javascript:alert(1)" // mal configurada: se oculta
        };
    }

    private readonly StoresFactory _factory;

    public DuelLinkStoresTests(StoresFactory factory) => _factory = factory;

    [Fact]
    public async Task MuestraSoloLasTiendasConUnaUrlValida()
    {
        var html = await _factory.CreateClient().GetStringAsync("/d/K3PXQ7");
        Assert.Contains("href=\"https://play.google.com/store/apps/details?id=com.sgrysoft.braintrain&amp;hl=es\"", html);
        Assert.Contains("Google Play", html);
        Assert.DoesNotContain("App Store", html);
        Assert.DoesNotContain("javascript:", html);
    }
}
