namespace BrainTrain.App.Core;

/// <summary>
/// The age that the store of the phone knows (Play Age Signals). The terms of Google let an app use it only to give each
/// age what is fit for it: the game decides with it whether it sells, and does not write it down, send it nor choose ads
/// with it.
/// </summary>
public interface IStoreAges
{
    /// <summary>The law of the place where the player is makes the store tell their age to the apps.</summary>
    Task<bool> MustTellAsync(CancellationToken ct = default);

    /// <summary>
    /// How many years the player has at the very least. Only for whoever <see cref="MustTellAsync"/>: anybody else would
    /// get a question of the store on their screen.
    /// </summary>
    /// <returns>null if the store does not tell it: it has not checked it yet, or they do not share it.</returns>
    Task<int?> GetAtLeastAsync(CancellationToken ct = default);
}
