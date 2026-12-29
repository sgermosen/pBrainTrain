using BrainTrain.Api;
using BrainTrain.Api.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BrainTrain.Tests;

/// <summary>
/// A1: las misiones del día salen de un hash estable. Los valores esperados se calcularon con
/// una implementación independiente (FNV-1a 64 + fmix64): si cambian, las misiones de todos
/// los usuarios cambiarían a mitad del día tras un despliegue.
/// </summary>
public class StableQuestsTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public StableQuestsTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void Fnv1a64_CoincideConLosVectoresDeReferencia()
    {
        Assert.Equal(0xcbf29ce484222325UL, StableHash.Fnv1a64(""));
        Assert.Equal(0xaf63dc4c8601ec8cUL, StableHash.Fnv1a64("a"));
        Assert.Equal(0x85944171f73967e8UL, StableHash.Fnv1a64("foobar"));
    }

    [Fact]
    public void HashEstable_DaUnValorFijo()
    {
        Assert.Equal(3748919275033961694UL, StableHash.Of("42|739931|quests-v1|q_daily1"));
    }

    [Theory]
    [InlineData(42L, "2026-11-12", "q_daily1,q_minigames2,q_perfect1")]
    [InlineData(42L, "2026-11-13", "q_correct20,q_daily1,q_perfect1")]
    [InlineData(1L, "2026-01-01", "q_correct20,q_focus1,q_perfect1")]
    [InlineData(987654321L, "2027-02-28", "q_sessions3,q_correct20,q_perfect1")]
    public void MisionesDelDia_SonFijasParaEntradasFijas(long userId, string day, string expected)
    {
        var quests = QuestService.TodayQuests(userId, DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expected, string.Join(',', quests.Select(q => q.Code)));
    }

    [Fact]
    public void MisionesDelDia_SonTresDistintas_YTodoElCatalogoSale()
    {
        var day = new DateOnly(2026, 11, 12);
        var seen = new HashSet<string>();
        for (var userId = 1L; userId <= 500; userId++)
        {
            var codes = QuestService.TodayQuests(userId, day).Select(q => q.Code).ToList();
            Assert.Equal(3, codes.Distinct().Count());
            Assert.Equal(codes, QuestService.TodayQuests(userId, day).Select(q => q.Code)); // repetible
            seen.UnionWith(codes);
        }
        Assert.Equal(QuestService.Catalog.Count, seen.Count); // la mezcla no deja misiones fuera
    }

    [Fact]
    public async Task Endpoint_DevuelveLasMisionesDelHashEstable()
    {
        var client = _factory.CreateClient();
        var auth = await client.NewGuestAsync();

        var quests = await (await client.GetAsync("/api/v1/quests")).ReadAs<List<QuestDto>>();
        var expected = QuestService.TodayQuests(auth.Profile.Id, _factory.Services.GetRequiredService<GameClock>().Today);
        Assert.Equal(expected.Select(q => q.Code), quests.Select(q => q.Code));
    }
}
