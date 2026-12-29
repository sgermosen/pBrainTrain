using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace BrainTrain.Tests;

/// <summary>B4: imágenes de preguntas, reactivar preguntas y la UI del panel.</summary>
public class AdminContentTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AdminContentTests(ApiFactory factory) => _factory = factory;

    private HttpClient Admin()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        return client;
    }

    private static byte[] Png(int size = 64)
    {
        var bytes = new byte[size];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Jpeg()
    {
        var bytes = new byte[64];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Webp()
    {
        var bytes = new byte[64];
        "RIFF"u8.CopyTo(bytes);
        "WEBP"u8.CopyTo(bytes.AsSpan(8));
        return bytes;
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes,
        string fileName = "foto.png", string field = "file")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png"); // se ignora: mandan los bytes
        form.Add(file, field, fileName);
        return await client.PostAsync("/api/admin/images", form);
    }

    private static async Task<string> UploadPathAsync(HttpClient client, byte[] bytes, string fileName = "foto.png") =>
        (await (await UploadAsync(client, bytes, fileName)).ReadAs<AdminImageUploadDto>()).Path;

    private static AdminQuestionRequest Question(string text, string? imagePath) => new(
        CategoryId: 5, QuestionType.MultipleChoice, Difficulty: 2, Text: text,
        Explanation: "Contando con calma.", FunFact: null,
        Choices: [new AdminChoiceDto("3", true), new AdminChoiceDto("4", false)],
        ImagePath: imagePath);

    private ValueTask<CatalogSnapshot> CatalogAsync() => _factory.Services.GetRequiredService<QuestionCatalog>().GetAsync();

    private async Task<bool> IsServedAsync(int id) => (await CatalogAsync()).AllQuestionIds.Contains(id);

    private static async Task AssertProblemAsync(HttpResponseMessage resp, HttpStatusCode status, string title)
    {
        Assert.Equal(status, resp.StatusCode);
        Assert.Equal(title, (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public async Task SubirPng_GuardaConNombreAleatorio_YSeSirveEnImgQ()
    {
        var admin = Admin();
        var bytes = Png();
        var path = await UploadPathAsync(admin, bytes, "mi foto.png");
        Assert.Matches(@"^/img/q/[0-9a-f]{32}\.png$", path);
        Assert.True(File.Exists(Path.Combine(_factory.ImagesPath, Path.GetFileName(path))));

        var served = await _factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(bytes, await served.Content.ReadAsByteArrayAsync());

        // Las imágenes del seed siguen saliendo de wwwroot.
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().GetAsync("/img/q/p1.png")).StatusCode);
    }

    [Fact]
    public async Task ElTipoSaleDeLosBytesMagicos_NoDelNombre()
    {
        var admin = Admin();
        Assert.EndsWith(".jpg", await UploadPathAsync(admin, Jpeg(), "engaño.png"));
        Assert.EndsWith(".webp", await UploadPathAsync(admin, Webp(), "foto.jpg"));
        Assert.EndsWith(".png", await UploadPathAsync(admin, Png(), "sin-extension"));
    }

    [Theory]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("GIF89a............")]
    public async Task UnArchivoQueNoEsPngJpgNiWebp_Responde415(string content) =>
        await AssertProblemAsync(await UploadAsync(Admin(), System.Text.Encoding.UTF8.GetBytes(content), "foto.png"),
            HttpStatusCode.UnsupportedMediaType, "unsupported_image");

    [Fact]
    public async Task HastaUnMega_YNiUnByteMas()
    {
        var admin = Admin();
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(admin, Png((int)QuestionImageStore.MaxBytes))).StatusCode);
        await AssertProblemAsync(await UploadAsync(admin, Png((int)QuestionImageStore.MaxBytes + 1)),
            HttpStatusCode.RequestEntityTooLarge, "image_too_large");
    }

    [Fact]
    public async Task SinArchivo_Responde400NoFile()
    {
        var admin = Admin();
        await AssertProblemAsync(await admin.PostJson("/api/admin/images", new { path = "x" }), HttpStatusCode.BadRequest, "no_file");

        using var empty = new MultipartFormDataContent { { new StringContent("hola"), "nota" } };
        await AssertProblemAsync(await admin.PostAsync("/api/admin/images", empty), HttpStatusCode.BadRequest, "no_file");

        await AssertProblemAsync(await UploadAsync(admin, []), HttpStatusCode.BadRequest, "no_file");
    }

    [Fact]
    public async Task SubirSinClave_Responde401_YNoGuardaNada()
    {
        var before = Directory.Exists(_factory.ImagesPath) ? Directory.GetFiles(_factory.ImagesPath).Length : 0;
        var resp = await UploadAsync(_factory.CreateClient(), Png());
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var after = Directory.Exists(_factory.ImagesPath) ? Directory.GetFiles(_factory.ImagesPath).Length : 0;
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task PreguntaConImagen_SeGuardaRelativa_YLlegaAlJuego()
    {
        var admin = Admin();
        var path = await UploadPathAsync(admin, Png());
        var text = $"¿Cuántos círculos ves? {Guid.NewGuid():N}";

        var created = await (await admin.PostJson("/api/admin/questions", Question(text, path))).ReadAs<AdminQuestionDto>();
        Assert.Equal(path.TrimStart('/'), created.ImagePath); // "img/q/…", como las del seed
        Assert.Equal(created.ImagePath, (await CatalogAsync()).QuestionsById[created.Id].ToDto().ImageUrl);

        var listed = await (await admin.GetAsync($"/api/admin/questions?page=0&search={Uri.EscapeDataString(text)}"))
            .ReadAs<List<AdminQuestionDto>>();
        Assert.Equal(created.ImagePath, Assert.Single(listed).ImagePath);

        // PUT reemplaza: con una imagen del seed vale; sin ImagePath queda sin imagen.
        var withSeed = await (await admin.PutAsJsonAsync($"/api/admin/questions/{created.Id}",
            Question(text, "img/q/p1.png"), TestClientExtensions.Json)).ReadAs<AdminQuestionDto>();
        Assert.Equal("img/q/p1.png", withSeed.ImagePath);
        var without = await (await admin.PutAsJsonAsync($"/api/admin/questions/{created.Id}",
            Question(text, null), TestClientExtensions.Json)).ReadAs<AdminQuestionDto>();
        Assert.Null(without.ImagePath);
        Assert.Null((await CatalogAsync()).QuestionsById[created.Id].ImagePath);
    }

    [Theory]
    [InlineData("../../appsettings.json")]
    [InlineData("img/q/../../appsettings.json")]
    [InlineData("/img/q/..%2Fx.png")]
    [InlineData("https://otro-sitio.example/x.png")]
    [InlineData("img/q/no-existe.png")]
    [InlineData("img/otra/p1.png")]
    [InlineData("img/q/p1.svg")]
    public async Task RutaDeImagenInvalida_Responde400BadImagePath(string imagePath) =>
        await AssertProblemAsync(await Admin().PostJson("/api/admin/questions", Question("¿Mala imagen?", imagePath)),
            HttpStatusCode.BadRequest, "bad_image_path");

    [Fact]
    public async Task DesactivarYReactivar_LaPreguntaVuelveAlJuego()
    {
        var admin = Admin();
        var created = await (await admin.PostJson("/api/admin/questions",
            Question($"¿Reactivable {Guid.NewGuid():N}?", null))).ReadAs<AdminQuestionDto>();
        Assert.True(await IsServedAsync(created.Id));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/questions/{created.Id}")).StatusCode);
        Assert.False(await IsServedAsync(created.Id));

        var activated = await (await admin.PostAsync($"/api/admin/questions/{created.Id}/activate", null))
            .ReadAs<AdminQuestionDto>();
        Assert.True(activated.IsActive);
        Assert.Equal(2, activated.Choices.Count);
        Assert.True(await IsServedAsync(created.Id));

        // Idempotente, y una que no existe → 404.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/admin/questions/{created.Id}/activate", null)).StatusCode);
        await AssertProblemAsync(await admin.PostAsync("/api/admin/questions/99999999/activate", null),
            HttpStatusCode.NotFound, "question_not_found");
    }

    [Fact]
    public async Task ElPanel_SubeImagenes_Reactiva_YBuscaUsuarios()
    {
        var html = await _factory.CreateClient().GetStringAsync("/admin/index.html");
        Assert.Contains("/api/admin/images", html);
        Assert.Contains("/activate", html);
        Assert.Contains("/api/admin/users", html);
        Assert.Contains("/reset-name", html);
        Assert.Contains("imagePath", html);
        Assert.Contains("replacedById", html);
    }
}

/// <summary>B4: Admin:Key exige 32+ caracteres y no puede ser el valor de ejemplo de la guía.</summary>
public class AdminKeyTests
{
    private sealed class KeyFactory(string key) : ApiFactory
    {
        protected override Dictionary<string, string?> ExtraSettings => new() { ["Admin:Key"] = key };
    }

    [Theory]
    [InlineData("", HttpStatusCode.ServiceUnavailable, "admin_disabled")]
    [InlineData("clave-corta-de-31-caracteres-xx", HttpStatusCode.ServiceUnavailable, "admin_key_insecure")]
    [InlineData(AdminKeyPolicy.GuideExample, HttpStatusCode.ServiceUnavailable, "admin_key_insecure")]
    [InlineData("clave-de-justo-32-caracteres-xyz", HttpStatusCode.OK, null)]
    public async Task ElPanelSoloSeHabilitaConUnaClaveSegura(string key, HttpStatusCode expected, string? title)
    {
        using var factory = new KeyFactory(key);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", key);

        var resp = await client.GetAsync("/api/admin/stats");
        Assert.Equal(expected, resp.StatusCode);
        if (title is not null)
            Assert.Equal(title, (await resp.ReadProblemAsync()).Title);
    }

    [Fact]
    public void Politica_LargoMinimoYValorDeEjemplo()
    {
        Assert.Equal(31, "clave-corta-de-31-caracteres-xx".Length);
        Assert.Equal(32, "clave-de-justo-32-caracteres-xyz".Length);
        Assert.False(AdminKeyPolicy.IsSecure(new string('k', 31)));
        Assert.True(AdminKeyPolicy.IsSecure(new string('k', 32)));
        Assert.False(AdminKeyPolicy.IsSecure(AdminKeyPolicy.GuideExample));
        Assert.False(AdminKeyPolicy.IsSecure("  " + AdminKeyPolicy.GuideExample.ToUpperInvariant() + " "));
    }

    [Fact]
    public void Politica_ComparaLaClaveExacta()
    {
        var key = new string('k', 40);
        Assert.True(AdminKeyPolicy.Matches(new StringValues(key), key));
        Assert.False(AdminKeyPolicy.Matches(new StringValues(key[..39]), key));
        Assert.False(AdminKeyPolicy.Matches(StringValues.Empty, key));
        Assert.False(AdminKeyPolicy.Matches(new StringValues([key, key]), key)); // dos headers: no
    }
}

/// <summary>B4 (unidad): reconocimiento de imágenes por bytes mágicos.</summary>
public class QuestionImageDetectionTests
{
    [Fact]
    public void DetectaPngJpgYWebp_YNadaMas()
    {
        Assert.Equal("png", QuestionImageStore.DetectExtension([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal("jpg", QuestionImageStore.DetectExtension([0xFF, 0xD8, 0xFF, 0xDB]));
        Assert.Equal("webp", QuestionImageStore.DetectExtension("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Null(QuestionImageStore.DetectExtension("RIFF\0\0\0\0WAVEfmt "u8)); // RIFF pero audio
        Assert.Null(QuestionImageStore.DetectExtension([0x89, 0x50, 0x4E]));       // PNG truncado
        Assert.Null(QuestionImageStore.DetectExtension("GIF89a"u8));
        Assert.Null(QuestionImageStore.DetectExtension([]));
    }
}
