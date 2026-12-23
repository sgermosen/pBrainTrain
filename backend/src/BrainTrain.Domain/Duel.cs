namespace BrainTrain.Domain;

/// <summary>
/// Asynchronous 1v1 duel: both players answer the SAME questions and their scores are compared. The challenger
/// plays first; then a rival joins with the 6-letter code or, if the duel is open to the public, at random.
/// </summary>
public class Duel
{
    public Guid Id { get; set; }

    /// <summary>Short code to share ("K3PXQ7"). The challenger gets it after playing.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Null if the challenger deleted their account: the duel stays for the rival, who sees it against
    /// "Jugador eliminado".
    /// </summary>
    public long? ChallengerUserId { get; set; }
    public User? Challenger { get; set; }

    /// <summary>
    /// Null while nobody has joined, or if the rival deleted their account (then OpponentJoinedAtUtc still says
    /// that somebody did).
    /// </summary>
    public long? OpponentUserId { get; set; }
    public User? Opponent { get; set; }

    /// <summary>The questions of both players.</summary>
    public string QuestionIdsCsv { get; set; } = string.Empty;

    /// <summary>Null until the challenger submits their game; nobody can join before that.</summary>
    public int? ChallengerScore { get; set; }
    public int? OpponentScore { get; set; }
    public int TotalCount { get; set; }

    /// <summary>true = whoever asks for a random rival can be matched with it.</summary>
    public bool IsOpenToPublic { get; set; }

    public DuelStatus Status { get; set; }

    /// <summary>Also the start of the challenger's game: the same instant.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>When the rival joined, which is also the start of their game and of their window to submit it.</summary>
    public DateTime? OpponentJoinedAtUtc { get; set; }

    /// <summary>When it was closed: complete (also because the rival abandoned it) or expired.</summary>
    public DateTime? CompletedAtUtc { get; set; }
}
