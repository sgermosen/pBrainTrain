using BrainTrain.Api.Services;

namespace BrainTrain.Api.Endpoints;

public static class StoreEndpoints
{
    public static void MapStore(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/store/catalog", (StoreService store) => Results.Ok(store.Catalog()))
            .CacheOutput("content");

        var g = app.MapGroup("/api/v1/store").RequireAuthorization();

        g.MapPost("/purchase", async (PurchaseRequest req, HttpContext http, StoreService store, CancellationToken ct) =>
                Results.Ok(await store.PurchaseAsync(http.User.UserId(), req, ct)))
            .RequireRateLimiting("purchases");

        g.MapPost("/refill-with-coins", async (HttpContext http, StoreService store, CancellationToken ct) =>
            Results.Ok(await store.RefillWithCoinsAsync(http.User.UserId(), ct)));

        // ---------- Avisos de reembolso (C3): sin sesión, los autentica cada tienda ----------
        // Google Play (RTDN): la suscripción push de Pub/Sub llama con el secreto en ?token=. 204 =
        // recibido; Pub/Sub reintenta todo lo que no sea 2xx (también el 503 sin configurar).
        app.MapPost("/api/v1/store/notifications/google", async (string? token, PubSubPushRequest? push,
            StoreNotificationService notifications, CancellationToken ct) =>
        {
            if (!notifications.GoogleConfigured)
                return Results.Problem(statusCode: 503, title: "store_googleplay_rtdn_not_configured",
                    detail: $"Las notificaciones de Google Play no están configuradas (Store__GooglePlay__RtdnToken de {StoreNotificationService.MinRtdnTokenLength}+ caracteres y Store__GooglePlay__PackageName).");
            if (!notifications.IsGoogleToken(token))
                return Results.Problem(statusCode: 401, title: "invalid_token", detail: "Token de notificación inválido.");
            if (push is not null)
                await notifications.HandleGoogleAsync(push, ct);
            return Results.NoContent();
        });

        // App Store Server Notifications V2: la firma de Apple (signedPayload) es la autenticación.
        app.MapPost("/api/v1/store/notifications/apple", async (AppleNotificationRequest? req,
            StoreNotificationService notifications, CancellationToken ct) =>
        {
            if (!notifications.AppleConfigured)
                return Results.Problem(statusCode: 503, title: "store_appstore_not_configured",
                    detail: "Las notificaciones del App Store no están configuradas (Store__AppStore__BundleId).");
            return await notifications.HandleAppleAsync(req?.SignedPayload, ct)
                ? Results.Ok()
                : Results.Problem(statusCode: 400, title: "invalid_signature", detail: "La notificación no viene firmada por Apple.");
        });
    }
}
