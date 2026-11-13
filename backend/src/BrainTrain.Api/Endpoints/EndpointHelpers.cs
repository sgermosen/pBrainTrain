using System.Security.Claims;
using BrainTrain.Api.Services;
using Microsoft.AspNetCore.Mvc;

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
        return "ip:" + (ctx.Connection.RemoteIpAddress?.ToString() ?? "anon");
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

    /// <summary>Convierte GameError en ProblemDetails uniformes para toda la API.</summary>
    public static async Task GameErrorMiddleware(HttpContext ctx, RequestDelegate next)
    {
        try
        {
            await next(ctx);
        }
        catch (GameError e)
        {
            ctx.Response.StatusCode = e.Status;
            await ctx.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = e.Status,
                Title = e.Code,
                Detail = e.Message
            });
        }
    }
}
