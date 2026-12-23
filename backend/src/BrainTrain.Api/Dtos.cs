using System.Text.Json.Serialization;
using BrainTrain.Domain;

namespace BrainTrain.Api;

// ---------- Auth ----------
public sealed record RegisterRequest(string Email, string Password, string DisplayName);
public sealed record LoginRequest(string Email, string Password);
public sealed record GuestRequest(string DeviceId, string? DisplayName);
public sealed record RefreshRequest(string RefreshToken);
public sealed record UpgradeRequest(string Email, string Password);
/// <summary>AllDevices = true revoca todos los refresh tokens del usuario (RefreshToken se ignora).</summary>
public sealed record LogoutRequest(string RefreshToken, bool AllDevices);
public sealed record AuthResponse(string AccessToken, string RefreshToken, int ExpiresInSeconds, ProfileDto Profile);
/// <summary>Pide el código de recuperación por correo → 202 siempre (no revela si el correo existe).</summary>
public sealed record ForgotPasswordRequest(string Email);
/// <summary>Código de 6 dígitos del correo + contraseña nueva → AuthResponse (inicia sesión).</summary>
public sealed record ResetPasswordRequest(string Email, string Code, string NewPassword);
/// <summary>Código de 8 caracteres para entrar al portal web desde la app (10 min, un solo uso).</summary>
public sealed record PortalCodeResponse(string Code, int ExpiresInSeconds);
public sealed record PortalLoginRequest(string Code);

// ---------- Perfil ----------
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

// ---------- Contenido ----------
public sealed record CategoryDto(int Id, string Slug, string Name, string Emoji, string Color, string Description);
public sealed record ChoiceDto(int Id, string Text);
public sealed record QuestionDto(int Id, int CategoryId, QuestionType Type, int Difficulty, string Text, string? ImageUrl, IReadOnlyList<ChoiceDto> Choices);

// ---------- Práctica offline = repaso (con respuestas: no otorga XP) ----------
public sealed record PracticeQuestionDto(
    int Id, int CategoryId, QuestionType Type, int Difficulty, string Text, string? ImageUrl,
    IReadOnlyList<ChoiceDto> Choices, int CorrectChoiceId, string Explanation, string? FunFact);
/// <summary>Solo preguntas de partidas ya completadas por el usuario. AvailableCount = cuántas vistas hay en total.</summary>
public sealed record PracticePackDto(DateTime GeneratedAtUtc, IReadOnlyList<PracticeQuestionDto> Questions, int AvailableCount);

// ---------- Juego ----------
public sealed record StartGameRequest([property: JsonRequired] GameMode Mode, int? CategoryId);
public sealed record StartGameResponse(Guid SessionId, IReadOnlyList<QuestionDto> Questions, LivesDto Lives);
public sealed record SubmitAnswer(int QuestionId, int? ChoiceId);
public sealed record SubmitGameRequest(IReadOnlyList<SubmitAnswer> Answers);
public sealed record AnswerResultDto(int QuestionId, int CorrectChoiceId, bool WasCorrect, string Explanation, string? FunFact);
public sealed record UnlockedAchievementDto(string Code, string Name, string Description, string Emoji, AchievementTier Tier, int XpReward, int CoinReward);
/// <summary>
/// CoinsEarned includes the coins of every level gained, also with the XP of the achievements; the coins of
/// the achievements themselves are in UnlockedAchievements.
/// </summary>
public sealed record GameResultDto(
    int Correct, int Total, int XpEarned, int CoinsEarned, bool IsPerfect,
    bool LevelUp, int Level, StreakDto Streak,
    IReadOnlyList<UnlockedAchievementDto> UnlockedAchievements,
    IReadOnlyList<AnswerResultDto> Results,
    ProfileDto Profile);

// ---------- Reto diario ----------
public sealed record DailyStatusDto(DateOnly Date, bool Completed, int? Correct, int? Total, int? XpEarned, Guid? SessionId, IReadOnlyList<QuestionDto>? Questions);

// ---------- Logros ----------
public sealed record AchievementDto(
    string Code, string Name, string Description, string Emoji, AchievementTier Tier,
    int XpReward, int CoinReward, int Threshold, AchievementCriteria Criteria,
    int Progress, bool Unlocked, DateTime? UnlockedAtUtc);

// ---------- Leaderboard ----------
public sealed record LeaderboardEntryDto(int Rank, string DisplayName, string AvatarCode, int WeeklyXp, int Level);
public sealed record LeaderboardDto(IReadOnlyList<LeaderboardEntryDto> Top, int? MyRank, int MyWeeklyXp);

// ---------- Ligas ----------
/// <summary>
/// Liga de la semana. PromoteAtXp = XP semanal total para subir a NextTierName (null en Leyenda);
/// StayXp = XP semanal mínimo para no bajar (0 en Bronce). La liga se evalúa al cerrar la semana
/// (WeekEndsUtc). RankInDivision/DivisionPlayers: puesto y jugadores de la división esta semana.
/// </summary>
public sealed record LeagueStatusDto(
    int Tier, string Name, int WeeklyXp, int? PromoteAtXp, string? NextTierName, int StayXp,
    DateTime WeekEndsUtc, int RankInDivision, int DivisionPlayers);

// ---------- Tienda ----------
public sealed record StoreProductDto(string ProductId, string Name, string Description, int Lives, int Coins, string PriceHint);
public sealed record StoreCatalogDto(IReadOnlyList<StoreProductDto> Products, int RefillCoinCost);
public sealed record PurchaseRequest([property: JsonRequired] StorePlatform Platform, string ProductId, string TransactionId, string Receipt);
public sealed record PurchaseResponse(int LivesGranted, int CoinsGranted, ProfileDto Profile);

// ---------- Avisos de reembolso de las tiendas ----------
/// <summary>Push de Pub/Sub (notificaciones en tiempo real de Google Play): message.data = DeveloperNotification en base64.</summary>
public sealed record PubSubPushRequest(PubSubMessage? Message, string? Subscription);
public sealed record PubSubMessage(string? Data, string? MessageId);
/// <summary>App Store Server Notifications V2: el JWS que firma Apple.</summary>
public sealed record AppleNotificationRequest(string? SignedPayload);

// ---------- Dispositivos ----------
public sealed record DeviceTokenRequest([property: JsonRequired] StorePlatform Platform, string Token);

// ---------- Anuncios recompensados ----------
public sealed record AdRewardResponse(LivesDto Lives, int RemainingToday, ProfileDto Profile);

// ---------- Minijuegos de entrenamiento ----------
public sealed record MinigameDto(string Code, string Name, string Emoji, string Description, int MaxXpPerSession);
public sealed record MinigameSubmitRequest(string Code, int Score, int DurationMs);
public sealed record MinigameResultDto(int XpEarned, int CoinsEarned, int DailyXpRemaining, StreakDto Streak, ProfileDto Profile);

// ---------- Sesiones de enfoque ----------
public sealed record FocusCompleteRequest(string Kind, int Seconds);
public sealed record FocusResultDto(int XpEarned, int DailyXpRemaining, StreakDto Streak, ProfileDto Profile);

// ---------- PayPal (portal web) ----------
public sealed record PayPalConfigDto(bool Enabled, string ClientId, string Currency, string Mode);
public sealed record PayPalCreateOrderRequest(string ProductId);
public sealed record PayPalCreateOrderResponse(string OrderId);
public sealed record PayPalCaptureRequest(string OrderId);

// ---------- Duels ----------
/// <summary>Code: null until the challenger has played, because nobody can join before that.</summary>
public sealed record DuelDto(
    Guid Id, string? Code, DuelStatus Status, string ChallengerName, string? OpponentName,
    int? MyScore, int? TheirScore, bool IAmChallenger, int TotalCount, DateTime CreatedAtUtc);
public sealed record DuelStartResponse(DuelDto Duel, Guid SessionId, IReadOnlyList<QuestionDto> Questions, LivesDto Lives);
public sealed record DuelCreateRequest(bool OpenToPublic);
public sealed record DuelJoinRequest(string Code);

// ---------- Misiones diarias ----------
public sealed record QuestDto(
    string Code, string Name, string Emoji, int Progress, int Target,
    int CoinReward, int XpReward, bool Completed, bool Claimed);
public sealed record QuestClaimResponse(int CoinsGranted, int XpGranted, ProfileDto Profile);

// ---------- Tienda de avatares ----------
public sealed record AvatarShopItemDto(string Code, int PriceCoins, bool Owned);
public sealed record AvatarBuyRequest(string Code);

// ---------- Radar de habilidades ----------
public sealed record SkillDto(int CategoryId, string Slug, string Name, string Emoji, int Answered, int Correct, double Accuracy);
public sealed record SkillsDto(bool Calibrated, IReadOnlyList<SkillDto> Skills);

// ---------- Administración ----------
public sealed record AdminStatsDto(
    int TotalUsers, int NewUsersToday, int DauToday, int SessionsToday,
    int PremiumActive, int ReceiptsTotal, int QuestionsActive);
public sealed record AdminChoiceDto(string Text, bool IsCorrect);
/// <summary>ImagePath: la ruta que devolvió POST /api/admin/images ("/img/q/…"); null o vacía = sin imagen.</summary>
public sealed record AdminQuestionRequest(
    int CategoryId, [property: JsonRequired] QuestionType Type, int Difficulty, string Text,
    string Explanation, string? FunFact, List<AdminChoiceDto> Choices, string? ImagePath = null);
/// <summary>
/// ImagePath as it is stored and reaches the app in QuestionDto.ImageUrl ("img/q/…", relative to the API).
/// ReplacedById: the question that took the place of this one, which can no longer be edited or switched on.
/// </summary>
public sealed record AdminQuestionDto(
    int Id, int CategoryId, QuestionType Type, int Difficulty, string Text,
    string Explanation, string? FunFact, bool IsActive, List<AdminChoiceDto> Choices, string? ImagePath, int? ReplacedById);
/// <summary>Imagen subida: ruta pública "/img/q/&lt;id&gt;.&lt;ext&gt;" para el ImagePath de la pregunta.</summary>
public sealed record AdminImageUploadDto(string Path);
/// <summary>Usuario para moderación. NameFlagged = su nombre actual no pasa la moderación (p. ej. de antes de existir).</summary>
public sealed record AdminUserDto(
    long Id, string DisplayName, string? Email, bool IsGuest, string AvatarCode,
    int Level, int Xp, int Coins, bool IsPremium, DateTime CreatedAtUtc, DateOnly? LastActivityDateUtc,
    bool NameFlagged);
/// <summary>Página (base 0) de la búsqueda de usuarios del admin; Total = coincidencias de la búsqueda.</summary>
public sealed record AdminUsersPageDto(IReadOnlyList<AdminUserDto> Users, int Page, int PageSize, int Total);

// ---------- Salud ----------
public sealed record ApiInfoDto(string Name, string Version, string Environment);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(GuestRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(UpgradeRequest))]
[JsonSerializable(typeof(LogoutRequest))]
[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(ForgotPasswordRequest))]
[JsonSerializable(typeof(ResetPasswordRequest))]
[JsonSerializable(typeof(PortalCodeResponse))]
[JsonSerializable(typeof(PortalLoginRequest))]
[JsonSerializable(typeof(ProfileDto))]
[JsonSerializable(typeof(UpdateProfileRequest))]
[JsonSerializable(typeof(DeleteAccountRequest))]
[JsonSerializable(typeof(LivesDto))]
[JsonSerializable(typeof(List<CategoryDto>))]
[JsonSerializable(typeof(StartGameRequest))]
[JsonSerializable(typeof(StartGameResponse))]
[JsonSerializable(typeof(SubmitGameRequest))]
[JsonSerializable(typeof(GameResultDto))]
[JsonSerializable(typeof(DailyStatusDto))]
[JsonSerializable(typeof(PracticePackDto))]
[JsonSerializable(typeof(List<AchievementDto>))]
[JsonSerializable(typeof(LeaderboardDto))]
[JsonSerializable(typeof(LeagueStatusDto))]
[JsonSerializable(typeof(StoreCatalogDto))]
[JsonSerializable(typeof(PurchaseRequest))]
[JsonSerializable(typeof(PurchaseResponse))]
[JsonSerializable(typeof(PubSubPushRequest))]
[JsonSerializable(typeof(AppleNotificationRequest))]
[JsonSerializable(typeof(DeviceTokenRequest))]
[JsonSerializable(typeof(AdRewardResponse))]
[JsonSerializable(typeof(List<MinigameDto>))]
[JsonSerializable(typeof(MinigameSubmitRequest))]
[JsonSerializable(typeof(MinigameResultDto))]
[JsonSerializable(typeof(FocusCompleteRequest))]
[JsonSerializable(typeof(FocusResultDto))]
[JsonSerializable(typeof(PayPalConfigDto))]
[JsonSerializable(typeof(PayPalCreateOrderRequest))]
[JsonSerializable(typeof(PayPalCreateOrderResponse))]
[JsonSerializable(typeof(PayPalCaptureRequest))]
[JsonSerializable(typeof(DuelDto))]
[JsonSerializable(typeof(List<DuelDto>))]
[JsonSerializable(typeof(DuelStartResponse))]
[JsonSerializable(typeof(DuelCreateRequest))]
[JsonSerializable(typeof(DuelJoinRequest))]
[JsonSerializable(typeof(List<QuestDto>))]
[JsonSerializable(typeof(QuestClaimResponse))]
[JsonSerializable(typeof(List<AvatarShopItemDto>))]
[JsonSerializable(typeof(AvatarBuyRequest))]
[JsonSerializable(typeof(SkillsDto))]
[JsonSerializable(typeof(AdminStatsDto))]
[JsonSerializable(typeof(AdminQuestionRequest))]
[JsonSerializable(typeof(AdminQuestionDto))]
[JsonSerializable(typeof(List<AdminQuestionDto>))]
[JsonSerializable(typeof(AdminImageUploadDto))]
[JsonSerializable(typeof(AdminUserDto))]
[JsonSerializable(typeof(AdminUsersPageDto))]
[JsonSerializable(typeof(ApiInfoDto))]
[JsonSerializable(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))]
public partial class ApiJsonContext : JsonSerializerContext;
