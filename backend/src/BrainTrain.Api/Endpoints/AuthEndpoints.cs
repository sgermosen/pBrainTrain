using BrainTrain.Api.Services;

namespace BrainTrain.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/auth").RequireRateLimiting("auth");

        g.MapPost("/register", async (RegisterRequest req, HttpContext http, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.RegisterAsync(req, EndpointHelpers.ClientAddress(http), ct)));

        g.MapPost("/login", async (LoginRequest req, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.LoginAsync(req, ct)));

        g.MapPost("/guest", async (GuestRequest req, HttpContext http, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.GuestAsync(req, EndpointHelpers.ClientAddress(http), ct)));

        g.MapPost("/refresh", async (RefreshRequest req, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.RefreshAsync(req, ct)));

        g.MapPost("/upgrade", async (UpgradeRequest req, HttpContext http, AuthService auth, CancellationToken ct) =>
                Results.Ok(await auth.UpgradeAsync(http.User.UserId(), req, ct)))
            .RequireAuthorization();

        // Recuperar contraseña (A6): código de 6 dígitos por correo → 202 siempre, exista o no el
        // correo (503 email_not_configured sin SMTP). Luego código + contraseña nueva → sesión.
        g.MapPost("/forgot-password", async (ForgotPasswordRequest req, HttpContext http, AuthService auth,
            CancellationToken ct) =>
        {
            await auth.ForgotPasswordAsync(req, http.Request.PreferredLanguage(), ct);
            return Results.Accepted();
        });

        g.MapPost("/reset-password", async (ResetPasswordRequest req, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.ResetPasswordAsync(req, ct)));

        // Portal web (B2): la app pide un código de un solo uso (10 min) y el portal lo canjea
        // por una sesión, así también un invitado puede comprar en la web.
        g.MapPost("/portal-code", async (HttpContext http, AuthService auth, CancellationToken ct) =>
                Results.Ok(await auth.CreatePortalCodeAsync(http.User.UserId(), ct)))
            .RequireAuthorization();

        g.MapPost("/portal-login", async (PortalLoginRequest req, AuthService auth, CancellationToken ct) =>
            Results.Ok(await auth.PortalLoginAsync(req, ct)));

        // Cerrar sesión: revoca el refresh token indicado (o todos con AllDevices) → 204.
        g.MapPost("/logout", async (LogoutRequest req, HttpContext http, AuthService auth, CancellationToken ct) =>
            {
                await auth.LogoutAsync(http.User.UserId(), req, ct);
                return Results.NoContent();
            })
            .RequireAuthorization();
    }
}
