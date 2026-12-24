using System.Net.Http.Json;
using BrainTrain.Api;
using BrainTrain.Api.Services;
using BrainTrain.Domain;
using BrainTrain.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrainTrain.Tests;

/// <summary>
/// B5: el seed se sincroniza en cada arranque en modo "solo agregar" por clave estable.
/// Cada prueba usa su propia base porque la modifica a fondo.
/// </summary>
public class SeedSyncTests
{
    private const int SeedQuestions = 169;   // 161 in questions.es.json + 8 with a picture
    private const int SeedAchievements = 26;
    private const string FirstQuestionText =
        "Todos los gatos tienen bigotes. Michi es un gato. ¿Qué podemos concluir con seguridad?";
    private const string FirstQuestionKey = "logica-c45fe247e666d642";
    private const string AdminKey = ApiFactory.AdminKey;

    private static async Task<SeedResult> ReseedAsync(ApiFactory factory, string? contentRoot = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var root = contentRoot ?? scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        return await SeedService.SeedAsync(db, root, NullLogger.Instance);
    }

    private static async Task WithDbAsync(ApiFactory factory, Func<AppDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public void ClaveCalculada_EsEstable_YNormalizaElTexto()
    {
        // Valores fijos calculados aparte: si cambian, las bases existentes duplicarían contenido.
        Assert.Equal(FirstQuestionKey, SeedService.ComputeSeedKey("logica", FirstQuestionText, null));
        Assert.Equal("percepcion-bb72721a3cef2477",
            SeedService.ComputeSeedKey("percepcion", "Observa la imagen: ¿cuántos triángulos hay?", "img/q/p1.png"));
        Assert.Equal("logica-b2c570be2704e392", SeedService.ComputeSeedKey("logica", "  ¿Qué   PASA? ", null));
        Assert.Equal("logica-b2c570be2704e392", SeedService.ComputeSeedKey("logica", "¿que pasa?", null));
        // La imagen distingue preguntas de texto idéntico.
        Assert.NotEqual(SeedService.ComputeSeedKey("percepcion", "Observa la imagen", "img/q/p1.png"),
            SeedService.ComputeSeedKey("percepcion", "Observa la imagen", "img/q/p5.png"));
    }

    [Fact]
    public async Task BaseNueva_CadaPreguntaSembradaTieneSuClaveUnica_YRearrancarNoCambiaNada()
    {
        using var factory = new ApiFactory();
        await WithDbAsync(factory, async db =>
        {
            var keys = await db.Questions.Select(q => q.SeedKey).ToListAsync();
            Assert.Equal(SeedQuestions, keys.Count);
            Assert.All(keys, Assert.NotNull);
            Assert.Equal(SeedQuestions, keys.Distinct().Count());
            Assert.Equal(FirstQuestionKey, (await db.Questions.SingleAsync(q => q.Text == FirstQuestionText)).SeedKey);
            Assert.Equal("percepcion-bb72721a3cef2477",
                (await db.Questions.SingleAsync(q => q.ImagePath == "img/q/p1.png")).SeedKey);
            Assert.Equal(SeedAchievements, await db.Achievements.CountAsync());
        });

        Assert.Equal(new SeedResult(0, 0, 0, 0), await ReseedAsync(factory));
        await WithDbAsync(factory, async db => Assert.Equal(SeedQuestions, await db.Questions.CountAsync()));
    }

    [Fact]
    public async Task BaseAnterior_SinClaves_SeEnlaza_YSoloLlegaLoQueFalta()
    {
        using var factory = new ApiFactory();
        int editedId = 0, adminId = 0;
        await WithDbAsync(factory, async db =>
        {
            // Una base de antes de B5: sin SeedKey, sin las preguntas con imagen (se agregaron al
            // seed después), con una pregunta sembrada editada en el admin y otra creada en el admin.
            var first = await db.Questions.SingleAsync(q => q.Text == FirstQuestionText);
            editedId = first.Id;
            first.Text = "Todos los gatos tienen bigotes y Michi es un gato. ¿Qué es seguro?";
            await db.SaveChangesAsync();
            await db.Questions.ExecuteUpdateAsync(s => s.SetProperty(q => q.SeedKey, (string?)null));
            await db.Questions.Where(q => q.ImagePath != null).ExecuteDeleteAsync();
            await db.Achievements.Where(a => a.Code == "primer_acierto").ExecuteDeleteAsync();

            var admin = new Question
            {
                CategoryId = first.CategoryId, Type = QuestionType.TrueFalse, Difficulty = 1,
                Text = "Pregunta del admin", Explanation = "Porque sí.", IsActive = true,
                Choices = [new Choice { Text = "Verdadero", IsCorrect = true }, new Choice { Text = "Falso", SortOrder = 1 }]
            };
            db.Questions.Add(admin);
            await db.SaveChangesAsync();
            adminId = admin.Id;
        });

        var result = await ReseedAsync(factory);
        Assert.Equal(new SeedResult(CategoriesAdded: 0, QuestionsAdded: 8, QuestionsLinked: SeedQuestions - 8,
            AchievementsAdded: 1), result);

        await WithDbAsync(factory, async db =>
        {
            Assert.Equal(SeedQuestions + 1, await db.Questions.CountAsync());
            Assert.Equal(SeedQuestions, await db.Questions.CountAsync(q => q.SeedKey != null));
            Assert.Equal(8, await db.Questions.CountAsync(q => q.ImagePath != null));
            Assert.Null((await db.Questions.SingleAsync(q => q.Id == adminId)).SeedKey);

            // La editada se enlazó por sus opciones y conserva la edición: no se re-sembró la original.
            var edited = await db.Questions.SingleAsync(q => q.Id == editedId);
            Assert.Equal(FirstQuestionKey, edited.SeedKey);
            Assert.StartsWith("Todos los gatos tienen bigotes y Michi", edited.Text);
            Assert.False(await db.Questions.AnyAsync(q => q.Text == FirstQuestionText));
            Assert.Equal(SeedAchievements, await db.Achievements.CountAsync());
        });

        Assert.Equal(new SeedResult(0, 0, 0, 0), await ReseedAsync(factory));
    }

    [Fact]
    public async Task ACorrectedQuestion_IsRecognisedInADatabaseThatHasItsOldWordsAndNoKey()
    {
        const string oldWords = "Si tienes 3 manzanas y tomas 2, ¿cuántas manzanas tienes?";
        const string key = "capciosas-f81dee991a5cdb10";
        Assert.Equal(key, SeedService.ComputeSeedKey("capciosas", oldWords, null));

        using var factory = new ApiFactory();
        await WithDbAsync(factory, async db =>
        {
            await db.Questions.Where(q => q.SeedKey == key).ExecuteUpdateAsync(s => s.SetProperty(q => q.Text, oldWords));
            await db.Questions.ExecuteUpdateAsync(s => s.SetProperty(q => q.SeedKey, (string?)null));
        });

        Assert.Equal(new SeedResult(0, QuestionsAdded: 0, QuestionsLinked: SeedQuestions, 0), await ReseedAsync(factory));
        await WithDbAsync(factory, async db =>
            Assert.Equal(oldWords, (await db.Questions.SingleAsync(q => q.SeedKey == key)).Text));
    }

    [Fact]
    public async Task LoEditadoODesactivadoEnElAdmin_NoSeTocaNiSeResiembra()
    {
        using var factory = new ApiFactory();
        var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);

        Question first = null!;
        int editedId = 0, disabledId = 0, replacedId = 0;
        await WithDbAsync(factory, async db =>
        {
            first = await db.Questions.AsNoTracking().Include(q => q.Choices).SingleAsync(q => q.Text == FirstQuestionText);
            editedId = first.Id;
            disabledId = (await db.Questions.OrderBy(q => q.Id).Skip(5).FirstAsync()).Id;
            replacedId = (await db.Questions.OrderBy(q => q.Id).Skip(6).FirstAsync()).Id;
            await db.Achievements.Where(a => a.Code == "primera_partida")
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Name, "Nombre del admin"));
        });

        async Task<int> EditAsync(int id, List<AdminChoiceDto> choices) =>
            (await (await admin.PutAsJsonAsync($"/api/admin/questions/{id}", new AdminQuestionRequest(
                CategoryId: 1, QuestionType.MultipleChoice, Difficulty: 2, Text: "Texto nuevo del admin",
                Explanation: "Explicación nueva.", FunFact: null, choices), TestClientExtensions.Json)).ReadAs<AdminQuestionDto>()).Id;

        // With its own options, corrected, it is the same question. With others, one that takes its place.
        Assert.Equal(editedId, await EditAsync(editedId,
            first.Choices.OrderBy(c => c.SortOrder).Select(c => new AdminChoiceDto(c.Text + " (revisada)", c.IsCorrect)).ToList()));
        Assert.NotEqual(replacedId, await EditAsync(replacedId,
            [new AdminChoiceDto("Sí", true), new AdminChoiceDto("No", false), new AdminChoiceDto("Tal vez", false)]));
        Assert.True((await admin.DeleteAsync($"/api/admin/questions/{disabledId}")).IsSuccessStatusCode);

        Assert.Equal(new SeedResult(0, 0, 0, 0), await ReseedAsync(factory));

        await WithDbAsync(factory, async db =>
        {
            var edited = await db.Questions.SingleAsync(q => q.Id == editedId);
            Assert.Equal("Texto nuevo del admin", edited.Text);
            Assert.Equal(FirstQuestionKey, edited.SeedKey); // an edit keeps the key
            Assert.False((await db.Questions.SingleAsync(q => q.Id == disabledId)).IsActive);
            Assert.False((await db.Questions.SingleAsync(q => q.Id == replacedId)).IsActive);
            Assert.Equal("Nombre del admin", (await db.Achievements.SingleAsync(a => a.Code == "primera_partida")).Name);
            Assert.Equal(SeedQuestions + 1, await db.Questions.CountAsync()); // the one that took the place of another
        });
    }

    [Fact]
    public async Task SeedConClaveExplicitaYCategoriaNueva_SeAgrega()
    {
        using var factory = new ApiFactory();
        var root = Path.Combine(Path.GetTempPath(), $"braintrain-seed-{Guid.NewGuid():N}");
        var seedDir = Directory.CreateDirectory(Path.Combine(root, "Data", "Seed")).FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(seedDir, "questions.es.json"), """
            {
              "categories": [
                { "slug": "logica", "name": "Otro nombre", "emoji": "x", "color": "#000000", "description": "no pisa la existente" },
                { "slug": "astronomia", "name": "Astronomía", "emoji": "🔭", "color": "#123456", "description": "Estrellas y planetas" }
              ],
              "questions": [
                { "key": "astro-001", "category": "astronomia", "type": "multiple_choice", "difficulty": 2,
                  "text": "¿Cuál es el planeta más grande del sistema solar?",
                  "choices": [ { "text": "Júpiter", "isCorrect": true }, { "text": "Marte", "isCorrect": false },
                               { "text": "Venus", "isCorrect": false } ],
                  "explanation": "Júpiter tiene más masa que todos los demás planetas juntos.", "funFact": null },
                { "key": "astro-001", "category": "astronomia", "type": "true_false", "difficulty": 1,
                  "text": "Clave repetida: se omite", "choices": [ { "text": "Verdadero", "isCorrect": true },
                  { "text": "Falso", "isCorrect": false } ], "explanation": "x", "funFact": null },
                { "category": "no-existe", "type": "true_false", "difficulty": 1, "text": "Categoría desconocida",
                  "choices": [ { "text": "Verdadero", "isCorrect": true }, { "text": "Falso", "isCorrect": false } ],
                  "explanation": "x", "funFact": null }
              ]
            }
            """);
            await File.WriteAllTextAsync(Path.Combine(seedDir, "achievements.es.json"), """
            { "achievements": [
              { "code": "astronauta", "name": "Astronauta", "description": "10 aciertos de astronomía", "emoji": "🚀",
                "tier": "silver", "xpReward": 100, "coinReward": 20, "criteriaType": "category_correct",
                "threshold": 10, "categorySlug": "astronomia" },
              { "code": "primera_partida", "name": "No pisa", "description": "ya existe", "emoji": "x", "tier": "gold",
                "xpReward": 1, "coinReward": 1, "criteriaType": "sessions_completed", "threshold": 99, "categorySlug": null }
            ] }
            """);

            var result = await ReseedAsync(factory, root);
            Assert.Equal(new SeedResult(CategoriesAdded: 1, QuestionsAdded: 1, QuestionsLinked: 0, AchievementsAdded: 1), result);

            await WithDbAsync(factory, async db =>
            {
                var astro = await db.Categories.SingleAsync(c => c.Slug == "astronomia");
                Assert.Equal(6, astro.SortOrder); // al final de las 6 existentes
                Assert.Equal("Lógica", (await db.Categories.SingleAsync(c => c.Slug == "logica")).Name);

                var question = await db.Questions.Include(q => q.Choices).SingleAsync(q => q.SeedKey == "astro-001");
                Assert.Equal(astro.Id, question.CategoryId);
                Assert.Equal(3, question.Choices.Count);
                Assert.False(await db.Questions.AnyAsync(q => q.Text == "Clave repetida: se omite"));

                var achievement = await db.Achievements.SingleAsync(a => a.Code == "astronauta");
                Assert.Equal(astro.Id, achievement.CategoryId);
                Assert.Equal(1, (await db.Achievements.SingleAsync(a => a.Code == "primera_partida")).Threshold);
            });
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }
}
