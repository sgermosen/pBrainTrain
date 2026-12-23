namespace BrainTrain.App.Core;

/// <summary>Textos de cada duelo de la lista (estado y quiénes juegan), también el de los vencidos (A5).</summary>
public static class DuelTexts
{
    /// <summary>"Ana vs Beto", con un marcador si aún no hay rival o si el duelo venció sin rival.</summary>
    public static string Title(DuelDto duel) =>
        $"{duel.ChallengerName} vs {duel.OpponentName ?? (duel.Status == DuelStatuses.Expired ? L.Duel_NoRivalName : L.Duel_WaitingRivalName)}";

    public static string Status(DuelDto duel) => duel.Status switch
    {
        DuelStatuses.WaitingOpponent => duel.Code is null ? L.Duel_StatusNotPlayedYet : L.Duel_StatusWaiting(duel.Code),
        DuelStatuses.InProgress => duel.MyScore is null ? L.Duel_StatusYourTurn : L.Duel_StatusWaitingRival,
        DuelStatuses.Expired => duel.OpponentName is null ? L.Duel_StatusExpiredNoRival : L.Duel_StatusExpired,
        _ when duel.MyScore > duel.TheirScore => L.Duel_StatusWon(duel.MyScore ?? 0, duel.TheirScore ?? 0),
        _ when duel.MyScore < duel.TheirScore => L.Duel_StatusLost(duel.MyScore ?? 0, duel.TheirScore ?? 0),
        _ => L.Duel_StatusTie(duel.MyScore ?? 0, duel.TheirScore ?? 0)
    };

    /// <summary>Only a duel that a rival can still join.</summary>
    public static bool CanShare(DuelDto duel) => duel is { Status: DuelStatuses.WaitingOpponent, Code: not null };
}
