using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

namespace BrainTrain.Api.Endpoints;

/// <summary>
/// Endpoints de administración (panel en /admin). Protegidos por clave estática
/// en el header X-Admin-Key (variable de entorno Admin__Key). Sin clave configurada
/// el área queda deshabilitada (503 admin_disabled), y también con una clave insegura:
/// de menos de 32 caracteres o el valor de ejemplo de la guía (503 admin_key_insecure).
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
            if (string.IsNullOrWhiteSpace(key))
                return Results.Problem(statusCode: 503, title: "admin_disabled",
                    detail: "Configura Admin__Key (32+ caracteres aleatorios, p. ej. openssl rand -hex 32) para habilitar la administración.");
            if (!AdminKeyPolicy.IsSecure(key))
                return Results.Problem(statusCode: 503, title: "admin_key_insecure",
                    detail: "Admin__Key es insegura: usa 32+ caracteres aleatorios (openssl rand -hex 32), no el valor de ejemplo de la guía.");
            if (!AdminKeyPolicy.Matches(ctx.HttpContext.Request.Headers["X-Admin-Key"], key))
                return Results.Problem(statusCode: 401, title: "bad_admin_key");
            return await next(ctx);
        });

        g.MapGet("/stats", async (AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var now = clock.UtcNow;
            var todayStart = clock.DayStartUtc(clock.DayOf(now));
            var today = await db.GameSessions.Where(s => s.StartedAtUtc >= todayStart)
                .GroupBy(_ => 1)
                .Select(g => new { Players = g.Select(s => s.UserId).Distinct().Count(), Games = g.Count() })
                .SingleOrDefaultAsync(ct);
            return Results.Ok(new AdminStatsDto(
                TotalUsers: await db.Users.CountAsync(ct),
                NewUsersToday: await db.Users.CountAsync(u => u.CreatedAtUtc >= todayStart, ct),
                DauToday: today?.Players ?? 0,
                SessionsToday: today?.Games ?? 0,
                PremiumActive: await db.Users.CountAsync(u => u.PremiumUntilUtc > now, ct),
                ReceiptsTotal: await db.PurchaseReceipts.CountAsync(r => !r.IsTest && r.RefundedAtUtc == null, ct),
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
            QuestionImageStore images, CancellationToken ct) =>
        {
            var (valid, error) = await ValidateAsync(req, db, images, ct);
            if (valid is null) return error!;

            var question = NewQuestion(valid);
            db.Questions.Add(question);
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.Ok(ToDto(question));
        });

        // Every field is sent: without ImagePath the question is left without image. An edit that makes it another
        // question (QuestionEditRules) switches it off and answers the one that takes its place.
        g.MapPut("/questions/{id:int}", (int id, AdminQuestionRequest req, AppDbContext db, QuestionCatalog catalog,
            QuestionImageStore images, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
        {
            var (edited, error) = await ValidateAsync(req, db, images, ct);
            if (edited is null) return error!;

            var question = await db.Questions.Include(q => q.Choices).FirstOrDefaultAsync(q => q.Id == id, ct);
            if (question is null) return Results.Problem(statusCode: 404, title: "question_not_found");
            if (question.ReplacedById is not null) return AlreadyReplaced(question);

            if (QuestionEditRules.MatchChoices(question.Choices, edited.Choices) is { } choices)
            {
                Fill(question, edited);
                for (var i = 0; i < choices.Count; i++)
                    (choices[i].Text, choices[i].SortOrder) = (edited.Choices[i].Text, i);
            }
            else
            {
                var replacement = NewQuestion(edited);
                replacement.IsActive = question.IsActive;
                question.IsActive = false;
                question.ReplacedBy = replacement;
                question = replacement;
            }
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.Ok(ToDto(question));
        }, ct));

        g.MapDelete("/questions/{id:int}", async (int id, AppDbContext db, QuestionCatalog catalog, CancellationToken ct) =>
        {
            var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == id, ct);
            if (question is null) return Results.Problem(statusCode: 404, title: "question_not_found");
            question.IsActive = false; // never deleted: there are games that have it
            await db.SaveChangesAsync(ct);
            catalog.Invalidate();
            return Results.NoContent();
        });

        // Switches a question on again, just as it was.
        g.MapPost("/questions/{id:int}/activate", async (int id, AppDbContext db, QuestionCatalog catalog,
            CancellationToken ct) =>
        {
            var question = await db.Questions.Include(q => q.Choices).FirstOrDefaultAsync(q => q.Id == id, ct);
            if (question is null) return Results.Problem(statusCode: 404, title: "question_not_found");
            if (question.ReplacedById is not null) return AlreadyReplaced(question);
            if (!question.IsActive)
            {
                question.IsActive = true;
                await db.SaveChangesAsync(ct);
                catalog.Invalidate();
            }
            return Results.Ok(ToDto(question));
        });

        // ---------- Imágenes de preguntas ----------
        // Multipart con el archivo en el campo "file": PNG, JPG o WebP de hasta 1 MB, reconocida por
        // sus bytes mágicos y guardada con nombre aleatorio → { "path": "/img/q/<id>.<ext>" }.
        g.MapPost("/images", async (HttpContext http, QuestionImageStore images, CancellationToken ct) =>
        {
            // La API limita los cuerpos a 64 KB; esta ruta admite la imagen más el sobre multipart.
            if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
                limit.MaxRequestBodySize = QuestionImageStore.MaxBytes + 64 * 1024;
            if (!http.Request.HasFormContentType)
                return NoImage();

            IFormCollection form;
            try
            {
                form = await http.Request.ReadFormAsync(ct);
            }
            catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return ImageTooLarge();
            }
            catch (InvalidDataException)
            {
                return Results.Problem(statusCode: 400, title: "bad_upload", detail: "El formulario de la subida no es válido.");
            }

            var file = form.Files.GetFile("file") ?? (form.Files.Count == 1 ? form.Files[0] : null);
            if (file is null || file.Length == 0)
                return NoImage();
            if (file.Length > QuestionImageStore.MaxBytes)
                return ImageTooLarge();

            var bytes = new byte[file.Length];
            await using (var stream = file.OpenReadStream())
                await stream.ReadExactlyAsync(bytes, ct);
            var extension = QuestionImageStore.DetectExtension(bytes);
            if (extension is null)
                return Results.Problem(statusCode: 415, title: "unsupported_image",
                    detail: "Solo se aceptan imágenes PNG, JPG o WebP.");

            return Results.Ok(new AdminImageUploadDto(await images.SaveAsync(bytes, extension, ct)));
        });

        // ---------- Usuarios: moderación de nombres ----------
        // Búsqueda por nombre, email o id; página base 0 de 20, del más nuevo al más viejo.
        g.MapGet("/users", async (AppDbContext db, GameClock clock, string? search, int? page, CancellationToken ct) =>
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
            var now = clock.UtcNow;
            return Results.Ok(new AdminUsersPageDto(rows.Select(r => ToUserDto(r, now)).ToList(), pageIndex, pageSize, total));
        });

        // Replaces the name with a neutral one ("Jugador1234"); the player can edit it again.
        g.MapPost("/users/{id:long}/reset-name", (long id, AppDbContext db, GameClock clock, CancellationToken ct) => ConcurrencyRetry.RunAsync(db, async () =>
        {
            var user = await db.Users.FindAsync([id], ct);
            if (user is null)
                return Results.Problem(statusCode: 404, title: "user_not_found", detail: "Usuario no encontrado.");
            user.DisplayName = DisplayNames.RandomPlayerName();
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToUserDto(new UserRow(user.Id, user.DisplayName, user.Email, user.IsGuest, user.AvatarCode,
                user.Level, user.Xp, user.Coins, user.PremiumUntilUtc, user.CreatedAtUtc, user.LastActivityDateUtc),
                clock.UtcNow));
        }, ct));
    }

    /// <summary>Proyección liviana de User para el listado (la fila completa es ancha).</summary>
    private sealed record UserRow(
        long Id, string DisplayName, string? Email, bool IsGuest, string AvatarCode, int Level, int Xp, int Coins,
        DateTime? PremiumUntilUtc, DateTime CreatedAtUtc, DateOnly? LastActivityDateUtc);

    private static AdminUserDto ToUserDto(UserRow u, DateTime now) => new(
        u.Id, u.DisplayName, u.Email, u.IsGuest, u.AvatarCode, u.Level, u.Xp, u.Coins,
        IsPremium: u.PremiumUntilUtc > now, u.CreatedAtUtc, u.LastActivityDateUtc,
        NameFlagged: !NameModeration.IsAllowed(u.DisplayName));

    /// <summary>The question ready to be stored (trimmed, the image path as the app gets it), or what is wrong with it.</summary>
    private static async Task<(AdminQuestionRequest? Valid, IResult? Error)> ValidateAsync(
        AdminQuestionRequest req, AppDbContext db, QuestionImageStore images, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Text) || string.IsNullOrWhiteSpace(req.Explanation))
            return (null, Results.Problem(statusCode: 400, title: "bad_question", detail: "Texto y explicación son obligatorios."));
        if (req.Choices is not { Count: >= 2 and <= 4 }
            || req.Choices.Any(c => string.IsNullOrWhiteSpace(c?.Text))
            || req.Choices.Count(c => c.IsCorrect) != 1)
            return (null, Results.Problem(statusCode: 400, title: "bad_choices",
                detail: "Entre 2 y 4 opciones con texto y exactamente una correcta."));
        if (!await db.Categories.AnyAsync(c => c.Id == req.CategoryId, ct))
            return (null, Results.Problem(statusCode: 400, title: "bad_category", detail: "Esa categoría no existe."));
        var (imagePath, imageError) = images.NormalizeQuestionPath(req.ImagePath);
        if (imageError is not null)
            return (null, Results.Problem(statusCode: 400, title: "bad_image_path", detail: imageError));

        return (req with
        {
            Difficulty = Math.Clamp(req.Difficulty, 1, 5),
            Text = req.Text.Trim(),
            Explanation = req.Explanation.Trim(),
            FunFact = string.IsNullOrWhiteSpace(req.FunFact) ? null : req.FunFact.Trim(),
            Choices = req.Choices.Select(c => c with { Text = c.Text.Trim() }).ToList(),
            ImagePath = imagePath
        }, null);
    }

    private static Question NewQuestion(AdminQuestionRequest valid)
    {
        var question = new Question
        {
            Choices = valid.Choices.Select((c, i) => new Choice { Text = c.Text, IsCorrect = c.IsCorrect, SortOrder = i }).ToList()
        };
        Fill(question, valid);
        return question;
    }

    /// <summary>Everything but the options.</summary>
    private static void Fill(Question question, AdminQuestionRequest valid)
    {
        question.CategoryId = valid.CategoryId;
        question.Type = valid.Type;
        question.Difficulty = valid.Difficulty;
        question.Text = valid.Text;
        question.Explanation = valid.Explanation;
        question.FunFact = valid.FunFact;
        question.ImagePath = valid.ImagePath;
    }

    private static IResult AlreadyReplaced(Question question) =>
        Results.Problem(statusCode: 409, title: "question_replaced",
            detail: $"La pregunta #{question.Id} fue reemplazada por la #{question.ReplacedById}: solo la conservan las partidas que ya la tenían.");

    private static IResult NoImage() =>
        Results.Problem(statusCode: 400, title: "no_file", detail: "Adjunta la imagen en el campo \"file\".");

    private static IResult ImageTooLarge() =>
        Results.Problem(statusCode: 413, title: "image_too_large", detail: "La imagen pesa más de 1 MB.");

    private static AdminQuestionDto ToDto(Question q) => new(
        q.Id, q.CategoryId, q.Type, q.Difficulty, q.Text, q.Explanation, q.FunFact, q.IsActive,
        q.Choices.OrderBy(c => c.SortOrder).Select(c => new AdminChoiceDto(c.Text, c.IsCorrect)).ToList(),
        q.ImagePath, q.ReplacedById);
}
