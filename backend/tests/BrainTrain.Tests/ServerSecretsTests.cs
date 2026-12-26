using System.Net;
using System.Net.Http.Json;
using BrainTrain.Api.Services;
using Microsoft.AspNetCore.Hosting;

namespace BrainTrain.Tests;

/// <summary>The secrets that anybody can read in the repository are not secrets: the server does not work with them.</summary>
public class ServerSecretsTests
{
    private const string DevelopmentKey = "dev-only-key-do-not-use-in-production-0123456789";
    private const string RtdnExample = "UN-SECRETO-LARGO-DE-16+CARACTERES";

    private sealed class JwtKeyFactory(string environment, string key) : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment(environment);
            builder.UseSetting("environment", environment);
            builder.UseSetting("Jwt:Key", key);
        }
    }

    private sealed class RtdnTokenFactory(string token) : ApiFactory
    {
        protected override Dictionary<string, string?> ExtraSettings => new()
        {
            ["Store:GooglePlay:PackageName"] = StoreApiFactory.AppId,
            ["Store:GooglePlay:RtdnToken"] = token
        };
    }

    [Theory]
    [InlineData("Production", "")]
    [InlineData("Production", "de-menos-de-32-caracteres")]
    [InlineData("Production", DevelopmentKey)]
    [InlineData("Staging", DevelopmentKey)]
    public void OutsideDevelopment_TheServerNeedsASessionKeyOfItsOwn(string environment, string key)
    {
        using var factory = new JwtKeyFactory(environment, key);
        var refusal = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("Jwt__Key", refusal.Message);
    }

    [Fact]
    public async Task WithAKeyOfItsOwn_TheServerStarts()
    {
        using var factory = new JwtKeyFactory("Production", $"{Guid.NewGuid():N}{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health")).StatusCode);
    }

    [Theory]
    [InlineData("quince-letras-x", HttpStatusCode.ServiceUnavailable)]
    [InlineData(RtdnExample, HttpStatusCode.ServiceUnavailable)]
    [InlineData("  un-secreto-largo-de-16+caracteres ", HttpStatusCode.ServiceUnavailable)]
    [InlineData("dieciseis-letras", HttpStatusCode.NoContent)]
    public async Task TheNoticesOfGooglePlay_NeedATokenThatIsNotTheExampleOfTheGuide(string token, HttpStatusCode expected)
    {
        using var factory = new RtdnTokenFactory(token);
        var notice = await factory.CreateClient().PostAsJsonAsync(
            $"/api/v1/store/notifications/google?token={Uri.EscapeDataString(token)}", new { message = new { data = "" } });
        Assert.Equal(expected, notice.StatusCode);
    }
}
