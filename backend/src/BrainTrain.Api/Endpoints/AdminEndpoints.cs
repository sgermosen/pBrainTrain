using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Endpoints;

/// <summary>
/// Endpoints de administración (panel en /admin). Protegidos por clave estática
/// en el header X-Admin-Key (variable de entorno Admin__Key). Si no hay clave
/// configurada, el área queda deshabilitada por completo.
/// </summary>
public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/admin");
        g.AddEndpointFilter(async (ctx, next) =>
        {
            var config = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var key = config["Admin:Key"];
            if (string.IsNullOrWhiteSpace(key) || key.Length < 16)
                return Results.Problem(statusCode: 503, title: "admin_disabled",
                    detail: "Configura Admin__Key (16+ caracteres) para habilitar la administración.");
            if (!ctx.HttpContext.Request.Headers.TryGetValue("X-Admin-Key", out var given) || given != key)
                return Results.Problem(statusCode: 401, title: "bad_admin_key");
            return await next(ctx);
        });

        g.MapGet("/stats", async (AppDbContext db, CancellationToken ct) =>
        {
            var todayStart = DateTime.UtcNow.Date;
            return Results.Ok(new AdminStatsDto(
                TotalUsers: await db.Users.CountAsync(ct),
                NewUsersToday: await db.Users.CountAsync(u => u.CreatedAtUtc >= todayStart, ct),
                DauToday: await db.GameSessions.Where(s => s.StartedAtUtc >= todayStart)
                    .Select(s => s.UserId).Distinct().CountAsync(ct),
                SessionsToday: await db.GameSessions.CountAsync(s => s.StartedAtUtc >= todayStart, ct),
                PremiumActive: await db.Users.CountAsync(u => u.PremiumUntilUtc > DateTime.UtcNow, ct),
                ReceiptsTotal: await db.PurchaseReceipts.CountAsync(ct),
                QuestionsActive: await db.Questions.CountAsync(q => q.IsActive, ct)));
        });

        g.MapGet("/questions", async (AppDbContext db, int page, string? search, CancellationToken ct) =>
        {
            var query = db.Questions.AsNoTracking().Include(q => q.Choices).AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(q => q.Text.Contains(search));
            var items = await query.OrderByDescending(q => q.Id)
                .Skip(Math.Max(0, page) * 20).Take(20)
                .ToListAsync(ct);
            return Results.Ok(items.Select(ToDto).ToList());
        });

        g.MapPost("/questions", async (AdminQuestionRequest req, AppDbContext db, QuestionCatalog catalog,
            CancellationToken ct) =>
        {
            var error = Validate(req);
            if (error is not null) return error;

            var question = new Question
            {
                CategoryId = req.CategoryId,
                Type = req.Type,
                Difficulty = Math.Clamp(req.Difficulty, 1, 5),
                Text = req.Text.Trim(),
                Explanation = req.Explanation.Trim(),
                FunFact = string.IsNullOrWhiteSpace(req.FunFact) ? null : req.FunFact.Trim(),
                IsActive = true
            };
            var order = 0;
            foreach (var c in req.Choices)
                question.Choices.Add(new Choice { Text = c.Text.Trim(), IsCorrect = c.IsCorrect, SortOrder = order++ });
            db.Questions.Add(question);
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.Ok(ToDto(question));
        });

        g.MapPut("/questions/{id:int}", async (int id, AdminQuestionRequest req, AppDbContext db,
            QuestionCatalog catalog, CancellationToken ct) =>
        {
            var error = Validate(req);
            if (error is not null) return error;

            var question = await db.Questions.Include(q => q.Choices).FirstOrDefaultAsync(q => q.Id == id, ct);
            if (question is null) return Results.Problem(statusCode: 404, title: "question_not_found");

            question.CategoryId = req.CategoryId;
            question.Type = req.Type;
            question.Difficulty = Math.Clamp(req.Difficulty, 1, 5);
            question.Text = req.Text.Trim();
            question.Explanation = req.Explanation.Trim();
            question.FunFact = string.IsNullOrWhiteSpace(req.FunFact) ? null : req.FunFact.Trim();
            db.Choices.RemoveRange(question.Choices);
            question.Choices.Clear();
            var order = 0;
            foreach (var c in req.Choices)
                question.Choices.Add(new Choice { Text = c.Text.Trim(), IsCorrect = c.IsCorrect, SortOrder = order++ });
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.Ok(ToDto(question));
        });

        g.MapDelete("/questions/{id:int}", async (int id, AppDbContext db, QuestionCatalog catalog, CancellationToken ct) =>
        {
            var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == id, ct);
            if (question is null) return Results.Problem(statusCode: 404, title: "question_not_found");
            question.IsActive = false; // borrado suave: las partidas históricas no se rompen
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.NoContent();
        });

        // ---------- Usuarios: moderación de nombres ----------
        // Búsqueda por nombre, email o id; página base 0 de 20, del más nuevo al más viejo.
        g.MapGet("/users", async (AppDbContext db, string? search, int? page, CancellationToken ct) =>
        {
            const int pageSize = 20;
            var pageIndex = Math.Max(0, page ?? 0);
            var query = db.Users.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                var id = long.TryParse(term, out var parsed) ? parsed : -1;
                // lower() en SQL: búsqueda sin distinguir mayúsculas en PostgreSQL y SQLite (los
                // emails ya se guardan en minúsculas).
                query = query.Where(u => u.Id == id
                                         || u.DisplayName.ToLower().Contains(term)
                                         || (u.Email != null && u.Email.Contains(term)));
            }

            var total = await query.CountAsync(ct);
            var rows = await query.OrderByDescending(u => u.Id)
                .Skip(pageIndex * pageSize).Take(pageSize)
                .Select(u => new UserRow(u.Id, u.DisplayName, u.Email, u.IsGuest, u.AvatarCode, u.Level, u.Xp,
                    u.Coins, u.PremiumUntilUtc, u.CreatedAtUtc, u.LastActivityDateUtc))
                .ToListAsync(ct);
            var now = DateTime.UtcNow;
            return Results.Ok(new AdminUsersPageDto(rows.Select(r => ToUserDto(r, now)).ToList(), pageIndex, pageSize, total));
        });

        // Cambia el nombre por uno neutro ("Jugador1234"); el usuario lo puede volver a editar.
        g.MapPost("/users/{id:long}/reset-name", async (long id, AppDbContext db, CancellationToken ct) =>
        {
            var user = await db.Users.FindAsync([id], ct);
            if (user is null)
                return Results.Problem(statusCode: 404, title: "user_not_found", detail: "Usuario no encontrado.");
            user.DisplayName = DisplayNames.RandomPlayerName();
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToUserDto(new UserRow(user.Id, user.DisplayName, user.Email, user.IsGuest, user.AvatarCode,
                user.Level, user.Xp, user.Coins, user.PremiumUntilUtc, user.CreatedAtUtc, user.LastActivityDateUtc),
                DateTime.UtcNow));
        });
    }

    /// <summary>Proyección liviana de User para el listado (la fila completa es ancha).</summary>
    private sealed record UserRow(
        long Id, string DisplayName, string? Email, bool IsGuest, string AvatarCode, int Level, int Xp, int Coins,
        DateTime? PremiumUntilUtc, DateTime CreatedAtUtc, DateOnly? LastActivityDateUtc);

    private static AdminUserDto ToUserDto(UserRow u, DateTime now) => new(
        u.Id, u.DisplayName, u.Email, u.IsGuest, u.AvatarCode, u.Level, u.Xp, u.Coins,
        IsPremium: u.PremiumUntilUtc > now, u.CreatedAtUtc, u.LastActivityDateUtc,
        NameFlagged: !NameModeration.IsAllowed(u.DisplayName));

    private static IResult? Validate(AdminQuestionRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Text) || string.IsNullOrWhiteSpace(req.Explanation))
            return Results.Problem(statusCode: 400, title: "bad_question", detail: "Texto y explicación son obligatorios.");
        if (req.Choices is not { Count: >= 2 and <= 4 } || req.Choices.Count(c => c.IsCorrect) != 1)
            return Results.Problem(statusCode: 400, title: "bad_choices",
                detail: "Entre 2 y 4 opciones con exactamente una correcta.");
        return null;
    }

    private static AdminQuestionDto ToDto(Question q) => new(
        q.Id, q.CategoryId, q.Type, q.Difficulty, q.Text, q.Explanation, q.FunFact, q.IsActive,
        q.Choices.OrderBy(c => c.SortOrder).Select(c => new AdminChoiceDto(c.Text, c.IsCorrect)).ToList());
}
