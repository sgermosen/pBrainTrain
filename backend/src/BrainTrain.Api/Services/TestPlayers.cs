using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>
/// Who can buy with play money: the sandboxes of PayPal and of the App Store, the license testers of Google Play and
/// the test receipts. In development, everybody; anywhere else, the players of Store:TestPlayerIds.
/// </summary>
public sealed class TestPlayers(IHostEnvironment environment, IOptions<StoreOptions> store)
{
    private readonly bool _everybody = environment.IsDevelopment();
    private readonly HashSet<long> _ids = [.. store.Value.TestPlayerIds];

    public bool Any => _everybody || _ids.Count > 0;

    /// <summary>Throws <see cref="GameError"/> 403 test_purchase, with that explanation, if the player is not one of them.</summary>
    public void Require(long userId, string explanation)
    {
        if (!_everybody && !_ids.Contains(userId))
            throw new GameError(403, "test_purchase", explanation);
    }
}
