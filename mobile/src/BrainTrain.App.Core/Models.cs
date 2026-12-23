namespace BrainTrain.App.Core;

// Modelos espejo de los DTOs del backend (serialización camelCase, enums como texto).

public sealed record GuestRequest(string DeviceId, string? DisplayName);
public sealed record RegisterRequest(string Email, string Password, string DisplayName);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record UpgradeRequest(string Email, string Password);
/// <summary>Cerrar sesión: revoca ese refresh token, o todos los de la cuenta con AllDevices.</summary>
public sealed record LogoutRequest(string RefreshToken, bool AllDevices);
public sealed record AuthResponse(string AccessToken, string RefreshToken, int ExpiresInSeconds, ProfileDto Profile);

// ---------- Recuperar contraseña y portal web ----------
/// <summary>Pide el código de 6 dígitos por correo → 202 siempre (no revela si el correo existe).</summary>
public sealed record ForgotPasswordRequest(string Email);
/// <summary>Código del correo + contraseña nueva → AuthResponse (inicia sesión y cierra las demás).</summary>
public sealed record ResetPasswordRequest(string Email, string Code, string NewPassword);
/// <summary>Código de 8 caracteres para entrar al portal web (10 min, un solo uso).</summary>
public sealed record PortalCodeResponse(string Code, int ExpiresInSeconds);
/// <summary>Lo que manda el portal web para canjear el código de la app.</summary>
public sealed record PortalLoginRequest(string Code);

public sealed record LivesDto(int Current, int Max, int SecondsToNextLife);
public sealed record StreakDto(int Current, int Best, bool ActiveToday);
public sealed record TotalsDto(int Answered, int Correct, int Sessions, int Perfect, int DailyChallenges);
public sealed record ProfileDto(
    long Id, string DisplayName, string AvatarCode, bool IsGuest, string? Email,
    int Xp, int Level, int XpIntoLevel, int XpForNextLevel,
    int Coins, LivesDto Lives, StreakDto Streak, int WeeklyXp, TotalsDto Totals,
    bool IsPremium, DateTime? PremiumUntilUtc, bool ShowAds,
    int LeagueTier, string LeagueName, bool Calibrated);
public sealed record UpdateProfileRequest(string? DisplayName, string? AvatarCode);
/// <summary>Borrar la cuenta: con email exige su contraseña; un invitado la deja en null.</summary>
public sealed record DeleteAccountRequest(string? Password);

public sealed record CategoryDto(int Id, string Slug, string Name, string Emoji, string Color, string Description);
public sealed record ChoiceDto(int Id, string Text);
public sealed record QuestionDto(int Id, int CategoryId, string Type, int Difficulty, string Text, string? ImageUrl, List<ChoiceDto> Choices);

// ---------- Práctica offline = repaso ----------
public sealed record PracticeQuestionDto(
    int Id, int CategoryId, string Type, int Difficulty, string Text, string? ImageUrl,
    List<ChoiceDto> Choices, int CorrectChoiceId, string Explanation, string? FunFact);
/// <summary>
/// Solo preguntas de partidas que el jugador ya completó (sus respuestas ya se le revelaron).
/// AvailableCount = cuántas preguntas vistas hay en total; 0 = todavía no hay repaso.
/// </summary>
public sealed record PracticePackDto(DateTime GeneratedAtUtc, List<PracticeQuestionDto> Questions, int AvailableCount);

public sealed record StartGameRequest(string Mode, int? CategoryId);
public sealed record StartGameResponse(Guid SessionId, List<QuestionDto> Questions, LivesDto Lives);
public sealed record SubmitAnswer(int QuestionId, int? ChoiceId);
public sealed record SubmitGameRequest(List<SubmitAnswer> Answers);
public sealed record AnswerResultDto(int QuestionId, int CorrectChoiceId, bool WasCorrect, string Explanation, string? FunFact);
public sealed record UnlockedAchievementDto(string Code, string Name, string Description, string Emoji, string Tier, int XpReward, int CoinReward);
public sealed record GameResultDto(
    int Correct, int Total, int XpEarned, int CoinsEarned, bool IsPerfect,
    bool LevelUp, int Level, StreakDto Streak,
    List<UnlockedAchievementDto> UnlockedAchievements,
    List<AnswerResultDto> Results,
    ProfileDto Profile);

public sealed record DailyStatusDto(DateOnly Date, bool Completed, int? Correct, int? Total, int? XpEarned);

public sealed record AchievementDto(
    string Code, string Name, string Description, string Emoji, string Tier,
    int XpReward, int CoinReward, int Threshold, string Criteria,
    int Progress, bool Unlocked, DateTime? UnlockedAtUtc);

public sealed record LeaderboardEntryDto(int Rank, string DisplayName, string AvatarCode, int WeeklyXp, int Level);
public sealed record LeaderboardDto(List<LeaderboardEntryDto> Top, int? MyRank, int MyWeeklyXp);

// ---------- Ligas ----------
/// <summary>
/// Liga de la semana. PromoteAtXp = XP semanal total para subir a NextTierName (null en Leyenda);
/// StayXp = XP semanal mínimo para no bajar (0 en Bronce). La liga se evalúa al cerrar la semana
/// (WeekEndsUtc). RankInDivision/DivisionPlayers: puesto y jugadores de la división esta semana.
/// </summary>
public sealed record LeagueStatusDto(
    int Tier, string Name, int WeeklyXp, int? PromoteAtXp, string? NextTierName, int StayXp,
    DateTime WeekEndsUtc, int RankInDivision, int DivisionPlayers);

/// <summary>Valores del parámetro scope de GET /api/v1/leaderboard/weekly.</summary>
public static class LeaderboardScopes
{
    /// <summary>Top de todos los jugadores (sin scope, como siempre).</summary>
    public const string Global = "global";
    /// <summary>Solo la liga del jugador esta semana (exige sesión).</summary>
    public const string Division = "division";
}

public sealed record StoreProductDto(string ProductId, string Name, string Description, int Lives, int Coins, string PriceHint);
public sealed record StoreCatalogDto(List<StoreProductDto> Products, int RefillCoinCost);
public sealed record PurchaseRequest(string Platform, string ProductId, string TransactionId, string Receipt);
public sealed record PurchaseResponse(int LivesGranted, int CoinsGranted, ProfileDto Profile);

public sealed record DeviceTokenRequest(string Platform, string Token);

// ---------- Sesiones de enfoque ----------
public sealed record FocusCompleteRequest(string Kind, int Seconds);
public sealed record FocusResultDto(int XpEarned, int DailyXpRemaining, StreakDto Streak, ProfileDto Profile);

// ---------- Anuncios recompensados ----------
public sealed record AdRewardResponse(LivesDto Lives, int RemainingToday, ProfileDto Profile);

// ---------- Minijuegos de entrenamiento ----------
public sealed record MinigameDto(string Code, string Name, string Emoji, string Description, int MaxXpPerSession);
public sealed record MinigameSubmitRequest(string Code, int Score, int DurationMs);
public sealed record MinigameResultDto(int XpEarned, int CoinsEarned, int DailyXpRemaining, StreakDto Streak, ProfileDto Profile);

// ---------- Duelos 1v1 ----------
/// <summary>Code: null until the challenger has played their game, because nobody can join before that.</summary>
public sealed record DuelDto(
    Guid Id, string? Code, string Status, string ChallengerName, string? OpponentName,
    int? MyScore, int? TheirScore, bool IAmChallenger, int TotalCount, DateTime CreatedAtUtc);
public sealed record DuelStartResponse(DuelDto Duel, Guid SessionId, List<QuestionDto> Questions, LivesDto Lives);
public sealed record DuelCreateRequest(bool OpenToPublic);
public sealed record DuelJoinRequest(string Code);

/// <summary>Estados de un duelo (enum DuelStatus del backend, como texto).</summary>
public static class DuelStatuses
{
    public const string WaitingOpponent = "WaitingOpponent";
    public const string InProgress = "InProgress";
    public const string Complete = "Complete";
    /// <summary>Cerrado sin resultado: nadie aceptó el reto a tiempo o nadie jugó dentro de su ventana.</summary>
    public const string Expired = "Expired";
}

// ---------- Misiones diarias ----------
public sealed record QuestDto(
    string Code, string Name, string Emoji, int Progress, int Target,
    int CoinReward, int XpReward, bool Completed, bool Claimed);
public sealed record QuestClaimResponse(int CoinsGranted, int XpGranted, ProfileDto Profile);

// ---------- Avatares y habilidades ----------
public sealed record AvatarShopItemDto(string Code, int PriceCoins, bool Owned);
public sealed record AvatarBuyRequest(string Code);
public sealed record SkillDto(int CategoryId, string Slug, string Name, string Emoji, int Answered, int Correct, double Accuracy);
public sealed record SkillsDto(bool Calibrated, List<SkillDto> Skills);

/// <summary>Modos de juego que entiende el backend.</summary>
public static class GameModes
{
    public const string Quick = "Quick";
    public const string Category = "Category";
    public const string Daily = "Daily";
    public const string Duel = "Duel";
    public const string Calibration = "Calibration";
}
