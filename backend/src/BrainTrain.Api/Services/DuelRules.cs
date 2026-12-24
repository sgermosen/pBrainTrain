using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

/// <summary>What to do with a duel when somebody looks at it (lazily, without jobs).</summary>
public enum DuelVerdict
{
    /// <summary>Nothing: it is closed, or somebody still has time to join or to play.</summary>
    None,
    /// <summary>It expires without a bonus: nobody can join it any more.</summary>
    Expire,
    /// <summary>Both have a score: the highest one wins.</summary>
    Complete,
    /// <summary>The rival did not submit in time and loses with a 0.</summary>
    OpponentAbandoned
}

/// <summary>
/// Pure rules of the expiry and abandonment of duels. Nobody can join until the challenger has a score, so a duel
/// in progress only waits for the rival. The window of a player is the one that gives session_expired when
/// submitting (Game:SessionExpiryMinutes), counted from the start of THEIR game: the challenger's starts when the
/// duel is created and the rival's when they join. Out of it a player can no longer submit, and neither can
/// somebody who deleted their account (their id is null), so the result is decided. A duel from the versions in
/// which the rival could go first, still without the score of the challenger, has nothing to compare: it expires.
/// </summary>
public static class DuelRules
{
    public static DuelVerdict Evaluate(Duel duel, DateTime nowUtc, TimeSpan waitingExpiry, TimeSpan sessionWindow)
    {
        switch (duel.Status)
        {
            case DuelStatus.WaitingOpponent:
                var age = nowUtc - duel.CreatedAtUtc;
                return duel.ChallengerUserId is null
                       || age > waitingExpiry
                       || (duel.ChallengerScore is null && age > sessionWindow)
                    ? DuelVerdict.Expire
                    : DuelVerdict.None;

            case DuelStatus.InProgress when duel.ChallengerScore is null:
                return DuelVerdict.Expire;

            case DuelStatus.InProgress when duel.OpponentScore is not null:
                return DuelVerdict.Complete;

            case DuelStatus.InProgress:
                return duel.OpponentUserId is null || nowUtc - duel.OpponentJoinedAtUtc > sessionWindow
                    ? DuelVerdict.OpponentAbandoned
                    : DuelVerdict.None;

            default:
                return DuelVerdict.None;
        }
    }

    /// <summary>Whether somebody took the challenge, also if they deleted their account afterwards (their id is null).</summary>
    public static bool HadOpponent(Duel duel) =>
        duel.OpponentUserId is not null || duel.OpponentJoinedAtUtc is not null
        || duel.Status is DuelStatus.InProgress or DuelStatus.Complete;
}
