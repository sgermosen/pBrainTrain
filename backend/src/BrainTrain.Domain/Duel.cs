namespace BrainTrain.Domain;

/// <summary>
/// Duelo asíncrono 1v1: ambos jugadores responden las MISMAS preguntas y se
/// comparan puntajes. Se une por código de 6 letras o por emparejamiento
/// aleatorio (duelos marcados abiertos al público).
/// </summary>
public class Duel
{
    public Guid Id { get; set; }

    /// <summary>Código corto para compartir (ej. "K3PXQ7").</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Null si el retador borró su cuenta: el duelo se conserva para el rival, que lo ve contra
    /// "Jugador eliminado".
    /// </summary>
    public long? ChallengerUserId { get; set; }
    public User? Challenger { get; set; }

    /// <summary>
    /// Null mientras nadie acepta el reto o si el rival borró su cuenta (entonces
    /// OpponentJoinedAtUtc sigue marcando que alguien se unió).
    /// </summary>
    public long? OpponentUserId { get; set; }
    public User? Opponent { get; set; }

    /// <summary>Preguntas compartidas por ambos jugadores.</summary>
    public string QuestionIdsCsv { get; set; } = string.Empty;

    public int? ChallengerScore { get; set; }
    public int? OpponentScore { get; set; }
    public int TotalCount { get; set; }

    /// <summary>true = entra al pool de emparejamiento aleatorio.</summary>
    public bool IsOpenToPublic { get; set; }

    public DuelStatus Status { get; set; }

    /// <summary>Creación del duelo = inicio de la partida del retador (misma marca de tiempo).</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Momento en que el rival se unió = inicio de su partida; marca su ventana para enviarla.</summary>
    public DateTime? OpponentJoinedAtUtc { get; set; }

    /// <summary>Momento del cierre: completo (también por abandono) o expirado.</summary>
    public DateTime? CompletedAtUtc { get; set; }
}
