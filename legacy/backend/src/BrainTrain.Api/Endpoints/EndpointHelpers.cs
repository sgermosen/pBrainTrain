using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using BrainTrain.Api.Services;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Endpoints;

public static class EndpointHelpers
{
    public static long UserId(this ClaimsPrincipal principal)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? principal.FindFirstValue("sub")
                  ?? throw new GameError(401, "no_token", "Token inválido.");
        return long.Parse(sub);
    }

    /// <summary>
    /// Partición del límite global: el id del usuario (claim sub que emite TokenService; el
    /// handler JWT lo mapea a NameIdentifier) si la petición trae un token válido, y si no la IP.
    /// Exige que UseAuthentication corra antes que UseRateLimiter.
    /// </summary>
    public static string RateLimitPartitionKey(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated == true
            && (ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.User.FindFirstValue("sub")) is { } sub)
            return "user:" + sub;
        return "ip:" + ClientAddress(ctx);
    }

    /// <summary>
    /// Whose requests count together when it is not a player: an IPv4 address or, in IPv6, its whole /64, because
    /// that is the least that a home gets and it can change address within it at will. Behind the reverse proxy it is
    /// the address that the proxy saw (UseForwardedHeaders).
    /// </summary>
    public static string ClientAddress(HttpContext ctx)
    {
        var address = ctx.Connection.RemoteIpAddress;
        if (address is null)
            return "anon";
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private static readonly string[] SupportedLanguages = ["es", "en", "pt"];

    /// <summary>
    /// Idioma preferido del cliente entre los de la app (es, en, pt) según Accept-Language, para
    /// los textos que arma el servidor (correos, páginas web). Por defecto, español.
    /// </summary>
    public static string PreferredLanguage(this HttpRequest request)
    {
        foreach (var lang in request.GetTypedHeaders().AcceptLanguage.OrderByDescending(l => l.Quality ?? 1))
        {
            var tag = lang.Value.Value;
            if (tag is null) continue;
            foreach (var supported in SupportedLanguages)
            {
                if (tag.Equals(supported, StringComparison.OrdinalIgnoreCase)
                    || tag.StartsWith(supported + "-", StringComparison.OrdinalIgnoreCase))
                    return supported;
            }
        }
        return "es";
    }

    public static IResult Problem(this GameError e) => Results.Problem(
        statusCode: e.Status,
        title: e.Code,
        detail: e.Message);

    /// <summary>
    /// Every error of the API as ProblemDetails: title = code, detail = the text the player sees. A
    /// save that failed stored nothing, so the client may send the same request again: 409 try_again.
    /// </summary>
    public static async Task GameErrorMiddleware(HttpContext ctx, RequestDelegate next)
    {
        try
        {
            await next(ctx);
        }
        catch (GameError e)
        {
            await WriteAsync(ctx, e);
        }
        catch (BadHttpRequestException e) when (!ctx.Response.HasStarted)
        {
            // Malformed, without body, or with a value that does not exist: a client older or newer than the API.
            ctx.RequestServices.GetRequiredService<ILogger<GameError>>().LogInformation(
                "{Method} {Path} cannot be read: {Reason}", ctx.Request.Method, ctx.Request.Path,
                e.InnerException?.Message ?? e.Message);
            await WriteAsync(ctx, new GameError(e.StatusCode, "bad_request",
                "No entendimos lo que envió la app. Actualízala y vuelve a intentarlo."));
        }
        catch (Exception e) when (!ctx.Response.HasStarted && (ConcurrencyRetry.IsConflict(e) || IsFailedSave(e)))
        {
            // Losing every try to other requests is bad luck; any other error needs somebody to look at it.
            ctx.RequestServices.GetRequiredService<ILogger<GameError>>().Log(
                ConcurrencyRetry.IsConflict(e) ? LogLevel.Warning : LogLevel.Error, e,
                "{Method} {Path} could not save its changes", ctx.Request.Method, ctx.Request.Path);
            ctx.Response.Headers.RetryAfter = "1";
            await WriteAsync(ctx, new GameError(409, "try_again",
                "No pudimos guardar los cambios. Espera unos segundos y vuelve a intentarlo."));
        }
    }

    private static Task WriteAsync(HttpContext ctx, GameError e)
    {
        ctx.Response.StatusCode = e.Status;
        return ctx.Response.WriteAsJsonAsync(new ProblemDetails { Status = e.Status, Title = e.Code, Detail = e.Message });
    }

    /// <summary>Npgsql wraps the DbUpdateException of a transient error (deadlock, timeout) in another exception.</summary>
    private static bool IsFailedSave(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is DbUpdateException)
                return true;
        }
        return false;
    }
}
