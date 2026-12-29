using System.Net;
using System.Net.Http.Headers;
using BrainTrain.Api;
using Microsoft.AspNetCore.Mvc;

namespace BrainTrain.Tests;

/// <summary>A small limit for each player, and one for their address that several of them fit in.</summary>
public sealed class TightGlobalLimitApiFactory : ApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["RateLimiting:GlobalPerMinute"] = "6",
        ["RateLimiting:AddressPerMinute"] = "20",
        ["RateLimiting:AuthPerMinute"] = "1000"
    };
}

/// <summary>Límite de credenciales chico (3/min) y global holgado.</summary>
public sealed class TightAuthLimitApiFactory : ApiFactory
{
    protected override Dictionary<string, string?> ExtraSettings => new()
    {
        ["RateLimiting:GlobalPerMinute"] = "1000",
        ["RateLimiting:AuthPerMinute"] = "3"
    };
}

/// <summary>A2: el cupo global se reparte por usuario (sub del JWT); sin sesión, por IP.</summary>
public class RateLimitingTests
{
    [Fact]
    public async Task DosUsuariosDesdeLaMismaIp_NoCompartenCupo()
    {
        using var factory = new TightGlobalLimitApiFactory();
        // Todas las peticiones del TestServer salen de la misma "IP".
        var a = factory.CreateClient();
        await a.NewGuestAsync("Ana");   // 1 del cupo anónimo de la IP
        var b = factory.CreateClient();
        await b.NewGuestAsync("Beto");  // 2 del cupo anónimo de la IP

        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/v1/me")).StatusCode);

        var limited = await a.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        var problem = await limited.ReadProblemAsync();
        Assert.Equal("rate_limited", problem.Title);

        // El otro usuario de la misma IP conserva su cupo completo...
        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.OK, (await b.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await b.GetAsync("/api/v1/me")).StatusCode);

        // ...y las peticiones sin sesión de esa IP van por su propio cupo (solo gastaron 2).
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/")).StatusCode);
    }

    /// <summary>The address is shared, so one player who insists must not leave the others without it.</summary>
    [Fact]
    public async Task WhatAPlayerSendsOverTheirLimit_DoesNotCountAgainstTheAddress()
    {
        using var factory = new TightGlobalLimitApiFactory();
        var (noisy, other) = (factory.CreateClient(), factory.CreateClient());
        await noisy.NewGuestAsync();
        await other.NewGuestAsync();

        for (var i = 0; i < 30; i++)
            await noisy.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task SinTokenAEndpointsProtegidos_TambienConsumeElCupoDeLaIp()
    {
        using var factory = new TightGlobalLimitApiFactory();
        var anon = factory.CreateClient();
        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await anon.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    public async Task TokenInvalido_CuentaComoLaIp()
    {
        using var factory = new TightGlobalLimitApiFactory();
        var forged = factory.CreateClient();
        forged.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "no-es-un-jwt");
        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await factory.CreateClient().GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task PoliticaDeCredenciales_SigueSiendoPorIp_AunqueHayaSesion()
    {
        using var factory = new TightAuthLimitApiFactory();
        var a = factory.CreateClient();
        await a.NewGuestAsync();         // 1 del cupo de credenciales de la IP
        var b = factory.CreateClient();
        await b.NewGuestAsync();         // 2
        var c = factory.CreateClient();
        await c.NewGuestAsync();         // 3

        // Un cuarto intento desde la misma IP se rechaza, aunque vaya con la sesión de otro usuario.
        var upgrade = await a.PostJson("/api/v1/auth/upgrade",
            new UpgradeRequest($"u{Guid.NewGuid():N}@test.com", "clave-segura-123"));
        Assert.Equal(HttpStatusCode.TooManyRequests, upgrade.StatusCode);

        // El resto de la API sigue respondiendo para ese usuario (límite global aparte).
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/v1/me")).StatusCode);
    }
}

public static class ProblemExtensions
{
    public static async Task<ProblemDetails> ReadProblemAsync(this HttpResponseMessage resp) =>
        System.Text.Json.JsonSerializer.Deserialize<ProblemDetails>(
            await resp.Content.ReadAsStringAsync(), TestClientExtensions.Json)!;
}
