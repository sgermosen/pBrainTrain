using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BrainTrain.Api;
using BrainTrain.Domain;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>What the client sent wrong is a 400 that says so: never a 500, and never a guess that costs a life.</summary>
public class BadInputTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public BadInputTests(ApiFactory factory) => _factory = factory;

    private async Task<HttpClient> GuestWithAdminKeyAsync()
    {
        var client = _factory.CreateClient();
        await client.NewGuestAsync();
        client.DefaultRequestHeaders.Add("X-Admin-Key", ApiFactory.AdminKey);
        return client;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, string body) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });

    /// <summary>The routes come from the server, so a new endpoint that reads a body is covered from the first day.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"a\":")]
    public async Task EveryEndpointWithABody_SurvivesOneThatSaysNothing(string body)
    {
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => (Endpoint: e, Body: e.Metadata.GetMetadata<IAcceptsMetadata>()))
            .Where(e => e.Body?.RequestType is not null)
            .ToList();
        Assert.True(endpoints.Count >= 20, $"Only {endpoints.Count} endpoints with a body found.");

        var broken = new List<string>();
        foreach (var (endpoint, accepted) in endpoints)
        {
            var client = await GuestWithAdminKeyAsync();
            var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();
            var path = Regex.Replace(endpoint.RoutePattern.RawText!, @"\{\w+:guid\}", game.SessionId.ToString());
            path = Regex.Replace(path, @"\{\w+:int\}", game.Questions[0].Id.ToString());
            Assert.DoesNotContain('{', path);
            var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0];

            var response = await SendAsync(client, method, path, body);

            var text = await response.Content.ReadAsStringAsync();
            var unreadable = body != "{}" && !accepted!.IsOptional;
            var expected = unreadable
                ? response.StatusCode == HttpStatusCode.BadRequest && text.Contains("\"bad_request\"")
                : response.StatusCode != HttpStatusCode.InternalServerError;
            if (!expected)
                broken.Add($"{method} {path}: {(int)response.StatusCode} {text[..Math.Min(120, text.Length)]}");
        }
        Assert.True(broken.Count == 0, string.Join('\n', broken));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"mode\":null}")]
    [InlineData("{\"mode\":99}")]
    [InlineData("{\"mode\":1,\"categoryId\":1}")] // defined, but modes travel by name
    [InlineData("{\"mode\":\"99\"}")]
    [InlineData("{\"mode\":\"Rapida\"}")]
    public async Task AModeThatDoesNotExist_StartsNoGame(string body)
    {
        var client = _factory.CreateClient();
        var userId = (await client.NewGuestAsync()).Profile.Id;

        var response = await SendAsync(client, "POST", "/api/v1/game/start", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await response.ReadProblemAsync()).Title);
        Assert.Equal(5, (await client.MeAsync()).Lives.Current);
        Assert.False(await _factory.WithDbAsync(db => db.GameSessions.AnyAsync(s => s.UserId == userId)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"answers\":null}")]
    [InlineData("{\"answers\":[null]}")]
    public async Task AGameSubmittedWithoutAnswers_StaysOpen(string body)
    {
        var client = await GuestWithAdminKeyAsync();
        var game = await (await client.StartGameAsync()).ReadAs<StartGameResponse>();

        var response = await SendAsync(client, "POST", $"/api/v1/game/{game.SessionId}/submit", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_answers", (await response.ReadProblemAsync()).Title);
        var answers = await _factory.AnswersAsync(game.Questions, correct: 7);
        Assert.Equal(7, (await (await client.SubmitGameAsync(game.SessionId, answers)).ReadAs<GameResultDto>()).Correct);
    }

    [Fact]
    public async Task ALoginWithoutPassword_IsRejected_LikeAWrongOne()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var client = _factory.CreateClient();
        await (await client.PostJson("/api/v1/auth/register", new RegisterRequest(email, "una-clave-larga", "Registrada"))).ReadAs<AuthResponse>();

        var response = await SendAsync(client, "POST", "/api/v1/auth/login", $"{{\"email\":\"{email}\"}}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("bad_credentials", (await response.ReadProblemAsync()).Title);
    }

    [Theory]
    [InlineData("/api/v1/auth/login", "{\"password\":\"una-clave-larga\"}", "bad_email")]
    [InlineData("/api/v1/me/devices", "{\"token\":\"un-token-de-fcm\"}", "bad_request")]
    [InlineData("/api/v1/me/devices", "{\"platform\":7,\"token\":\"un-token-de-fcm\"}", "bad_request")]
    [InlineData("/api/v1/store/purchase", "{\"productId\":\"braintrain.coins.pack300\",\"transactionId\":\"t\",\"receipt\":\"r\"}", "bad_request")]
    [InlineData("/api/v1/store/purchase", "{\"platform\":\"99\",\"productId\":\"braintrain.coins.pack300\",\"transactionId\":\"t\",\"receipt\":\"TEST-OK\"}", "bad_request")]
    [InlineData("/api/admin/questions", "{\"categoryId\":1,\"text\":\"¿A?\",\"explanation\":\"B\",\"choices\":[{\"text\":\"1\",\"isCorrect\":true},{\"text\":\"2\"}]}", "bad_request")]
    [InlineData("/api/admin/questions", "{\"categoryId\":1,\"type\":7,\"text\":\"¿A?\",\"explanation\":\"B\",\"choices\":[{\"text\":\"1\",\"isCorrect\":true},{\"text\":\"2\"}]}", "bad_request")]
    [InlineData("/api/admin/questions", "{\"categoryId\":1,\"type\":\"MultipleChoice\",\"text\":\"¿A?\",\"explanation\":\"B\",\"choices\":[{\"text\":\"1\",\"isCorrect\":true},null]}", "bad_choices")]
    [InlineData("/api/admin/questions", "{\"categoryId\":1,\"type\":\"MultipleChoice\",\"text\":\"¿A?\",\"explanation\":\"B\",\"choices\":[{\"text\":\"1\",\"isCorrect\":true},{}]}", "bad_choices")]
    [InlineData("/api/admin/questions", "{\"type\":\"MultipleChoice\",\"text\":\"¿A?\",\"explanation\":\"B\",\"choices\":[{\"text\":\"1\",\"isCorrect\":true},{\"text\":\"2\"}]}", "bad_category")]
    public async Task WhatIsMissingOrDoesNotExist_Answers400(string path, string body, string code)
    {
        var response = await SendAsync(await GuestWithAdminKeyAsync(), "POST", path, body);

        Assert.Equal((HttpStatusCode.BadRequest, code), (response.StatusCode, (await response.ReadProblemAsync()).Title));
    }
}
