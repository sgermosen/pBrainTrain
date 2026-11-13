using BrainTrain.Domain;

namespace BrainTrain.Api.Services;

/// <summary>Qué hacer con un duelo abierto al evaluarlo (perezosamente, sin jobs).</summary>
public enum DuelVerdict
{
    /// <summary>Sigue abierto: alguien aún puede jugar.</summary>
    None,
    /// <summary>Expira sin bono: nadie aceptó a tiempo, o nadie envió su partida.</summary>
    Expire,
    /// <summary>Ambos enviaron: se completa y gana el puntaje más alto.</summary>
    Complete,
    /// <summary>El retador no envió a tiempo y el rival sí: pierde por abandono (puntaje 0).</summary>
    ChallengerAbandoned,
    /// <summary>El rival no envió a tiempo y el retador sí: pierde por abandono (puntaje 0).</summary>
    OpponentAbandoned
}

/// <summary>
/// Reglas puras de expiración y abandono de duelos. La "ventana" de cada jugador es la misma
/// que produce session_expired al enviar (Game:SessionExpiryMinutes) contada desde el inicio
/// de SU partida: la del retador empieza al crear el duelo; la del rival, al unirse. Pasada su
/// ventana, un jugador ya no puede enviar, así que el resultado queda decidido.
/// </summary>
public static class DuelRules
{
    public static DuelVerdict Evaluate(Duel duel, DateTime nowUtc, TimeSpan waitingExpiry, TimeSpan sessionWindow)
    {
        if (duel.Status is DuelStatus.Complete or DuelStatus.Expired)
            return DuelVerdict.None;

        var challengerGone = duel.ChallengerScore is null && nowUtc - duel.CreatedAtUtc > sessionWindow;

        if (duel.Status == DuelStatus.WaitingOpponent)
        {
            // Nadie aceptó en el plazo, o el retador abandonó su partida: ya no hay duelo que jugar.
            return nowUtc - duel.CreatedAtUtc > waitingExpiry || challengerGone
                ? DuelVerdict.Expire
                : DuelVerdict.None;
        }

        // En curso. Ambos puntajes presentes (p. ej. dos envíos simultáneos): se cierra normal.
        if (duel.ChallengerScore is not null && duel.OpponentScore is not null)
            return DuelVerdict.Complete;

        var opponentStart = duel.OpponentJoinedAtUtc ?? duel.CreatedAtUtc;
        var opponentGone = duel.OpponentScore is null && nowUtc - opponentStart > sessionWindow;

        if (challengerGone && opponentGone) return DuelVerdict.Expire;
        if (challengerGone && duel.OpponentScore is not null) return DuelVerdict.ChallengerAbandoned;
        if (opponentGone && duel.ChallengerScore is not null) return DuelVerdict.OpponentAbandoned;
        return DuelVerdict.None; // alguien sigue dentro de su ventana
    }
}
