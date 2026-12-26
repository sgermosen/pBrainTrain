using System.Net;
using BrainTrain.Api;

namespace BrainTrain.Tests;

/// <summary>Guessing the password of one account from many addresses goes around the limit of each address, not this one.</summary>
public class WrongPasswordTests : IClassFixture<ApiFactory>
{
    private const string Password = "clave-segura-123";

    private readonly ApiFactory _factory;

    public WrongPasswordTests(ApiFactory factory) => _factory = factory;

    private async Task<string> AccountAsync()
    {
        var email = $"{Guid.NewGuid():N}@test.com";
        await (await _factory.CreateClient().PostJson("/api/v1/auth/register", new RegisterRequest(email, Password, "Ana"))).ReadAs<AuthResponse>();
        return email;
    }

    private Task<HttpResponseMessage> LogInAsync(string email, string password = Password) =>
        _factory.CreateClient().PostJson("/api/v1/auth/login", new LoginRequest(email, password));

    private async Task GuessAsync(string email, int times)
    {
        for (var i = 0; i < times; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync(email, $"intento-{i}")).StatusCode);
    }

    [Fact]
    public async Task AfterTenWrongPasswords_TheAccountWaits_AndTheOthersDoNot()
    {
        var (attacked, other) = (await AccountAsync(), await AccountAsync());
        await GuessAsync(attacked, times: 10);

        var refused = await LogInAsync(attacked);
        Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"), (refused.StatusCode, (await refused.ReadProblemAsync()).Title));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogInAsync($" {attacked.ToUpperInvariant()} ")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync(other)).StatusCode);
    }

    [Fact]
    public async Task FewWrongPasswords_ChangeNothing()
    {
        var email = await AccountAsync();
        await GuessAsync(email, times: 9);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogInAsync(email)).StatusCode); // the right ones do not count
    }

    /// <summary>Otherwise the wait would tell which emails have an account.</summary>
    [Fact]
    public async Task AnEmailWithoutAccount_WaitsJustTheSame()
    {
        var email = $"{Guid.NewGuid():N}@test.com";
        await GuessAsync(email, times: 10);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogInAsync(email)).StatusCode);
    }
}
