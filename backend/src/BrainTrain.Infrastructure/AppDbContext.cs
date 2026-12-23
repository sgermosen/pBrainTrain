using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BrainTrain.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Choice> Choices => Set<Choice>();
    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<UserCategoryStat> UserCategoryStats => Set<UserCategoryStat>();
    public DbSet<DailyChallengeEntry> DailyChallengeEntries => Set<DailyChallengeEntry>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();
    public DbSet<PurchaseReceipt> PurchaseReceipts => Set<PurchaseReceipt>();
    public DbSet<Duel> Duels => Set<Duel>();
    public DbSet<AuthCode> AuthCodes => Set<AuthCode>();
    public DbSet<AdRewardGrant> AdRewardGrants => Set<AdRewardGrant>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChangedRows();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PrepareChangedRows();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void PrepareChangedRows()
    {
        foreach (var entry in ChangeTracker.Entries()) // includes DetectChanges
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;
            if (entry is { Entity: User, State: EntityState.Modified })
                AdvanceVersion(entry);
            TruncateTimestampsToMicroseconds(entry);
        }
    }

    /// <summary>Counts from the version that was read, so a second save after a failed one does not skip a number.</summary>
    private static void AdvanceVersion(EntityEntry user)
    {
        var version = user.Property(nameof(User.Version));
        version.CurrentValue = (int)version.OriginalValue! + 1;
    }

    /// <summary>
    /// PostgreSQL stores dates with microsecond precision and .NET carries tenths of a microsecond.
    /// Without this, the date the API returned right after saving (the one in memory) was not the date
    /// read back later: the PremiumUntilUtc of a purchase and the one of its idempotent retry differed
    /// by less than 1 µs. Truncating the entity itself keeps memory and database identical, in
    /// PostgreSQL (production) and in SQLite (development and tests).
    /// </summary>
    private static void TruncateTimestampsToMicroseconds(EntityEntry entry)
    {
        foreach (var property in entry.Properties)
        {
            if (entry.State == EntityState.Modified && !property.IsModified)
                continue;
            if (property.CurrentValue is DateTime value && value.Ticks % TimeSpan.TicksPerMicrosecond != 0)
                property.CurrentValue = new DateTime(value.Ticks - value.Ticks % TimeSpan.TicksPerMicrosecond, value.Kind);
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<User>(e =>
        {
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(40);
            e.Property(x => x.AvatarCode).HasMaxLength(24);
            e.Property(x => x.DeviceId).HasMaxLength(128);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.DeviceId).IsUnique();
            // Cubre la consulta del leaderboard semanal: WHERE WeekStart = X ORDER BY WeeklyXp DESC
            e.HasIndex(x => new { x.WeekStartUtc, x.WeeklyXp }).IsDescending(false, true);
            // Y la de una división (liga): WHERE WeekStart = X AND LeagueTier = T ORDER BY WeeklyXp DESC
            e.HasIndex(x => new { x.WeekStartUtc, x.LeagueTier, x.WeeklyXp }).IsDescending(false, false, true);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.Property(x => x.TokenHash).HasMaxLength(88);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AuthCode>(e =>
        {
            e.Property(x => x.CodeHash).HasMaxLength(88);
            // Canje del portal: se busca por hash. Recuperar contraseña: por usuario y propósito.
            e.HasIndex(x => new { x.Purpose, x.CodeHash });
            e.HasIndex(x => new { x.UserId, x.Purpose });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DeviceToken>(e =>
        {
            e.Property(x => x.Token).HasMaxLength(512);
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Category>(e =>
        {
            e.Property(x => x.Slug).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Emoji).HasMaxLength(8);
            e.Property(x => x.Color).HasMaxLength(9);
            e.Property(x => x.Description).HasMaxLength(300);
            e.HasIndex(x => x.Slug).IsUnique();
        });

        b.Entity<Question>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(600);
            e.Property(x => x.Explanation).HasMaxLength(800);
            e.Property(x => x.FunFact).HasMaxLength(500);
            e.Property(x => x.ImagePath).HasMaxLength(200);
            e.Property(x => x.SeedKey).HasMaxLength(64);
            // Única entre las sembradas; las del admin quedan en NULL (PostgreSQL y SQLite admiten varios NULL).
            e.HasIndex(x => x.SeedKey).IsUnique();
            // Cubre la selección de preguntas por categoría/dificultad activas
            e.HasIndex(x => new { x.CategoryId, x.IsActive, x.Difficulty });
            e.HasOne(x => x.Category).WithMany(c => c.Questions)
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
            // Of two edits at once, only one replaces the question.
            e.Property(x => x.ReplacedById).IsConcurrencyToken();
            e.HasOne(x => x.ReplacedBy).WithMany().HasForeignKey(x => x.ReplacedById).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Choice>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(300);
            e.HasIndex(x => x.QuestionId);
            e.HasOne(x => x.Question).WithMany(q => q.Choices)
                .HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<GameSession>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever(); // Guid generado en app: evita ida y vuelta
            e.Property(x => x.QuestionIdsCsv).HasMaxLength(400);
            e.HasIndex(x => new { x.UserId, x.StartedAtUtc });
            e.HasIndex(x => new { x.StartedAtUtc, x.UserId }); // the games and players of a day, for the admin panel
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<UserCategoryStat>(e =>
        {
            e.HasKey(x => new { x.UserId, x.CategoryId });
        });

        b.Entity<DailyChallengeEntry>(e =>
        {
            e.HasKey(x => new { x.UserId, x.DateUtc });
        });

        b.Entity<Achievement>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(60);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.Emoji).HasMaxLength(8);
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<UserAchievement>(e =>
        {
            e.HasKey(x => new { x.UserId, x.AchievementId });
            e.HasOne(x => x.User).WithMany(u => u.Achievements)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Achievement).WithMany()
                .HasForeignKey(x => x.AchievementId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Duel>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            // Only one request moves a duel to its next status: one rival gets in, one bonus is paid.
            e.Property(x => x.Status).IsConcurrencyToken();
            e.Property(x => x.Code).HasMaxLength(8);
            e.Property(x => x.QuestionIdsCsv).HasMaxLength(400);
            e.HasIndex(x => x.Code).IsUnique();
            // Cubre el matchmaking aleatorio: duelos públicos esperando rival, del más antiguo al
            // más nuevo, y la expiración perezosa de los que ya no se pueden jugar.
            e.HasIndex(x => new { x.IsOpenToPublic, x.Status, x.CreatedAtUtc });
            e.HasIndex(x => x.ChallengerUserId);
            e.HasIndex(x => x.OpponentUserId);
            // Borrar una cuenta no borra los duelos de los demás: el jugador queda en null y se
            // muestra como "Jugador eliminado" (AccountService borra los que ya no tienen a nadie).
            e.HasOne(x => x.Challenger).WithMany().HasForeignKey(x => x.ChallengerUserId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Opponent).WithMany().HasForeignKey(x => x.OpponentUserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PurchaseReceipt>(e =>
        {
            e.Property(x => x.ProductId).HasMaxLength(120);
            e.Property(x => x.TransactionId).HasMaxLength(256);
            e.Property(x => x.ReceiptHash).HasMaxLength(88);
            e.HasIndex(x => new { x.Platform, x.TransactionId }).IsUnique();
            e.HasIndex(x => x.UserId);
            // Al borrar la cuenta el recibo se conserva anonimizado (anti-replay y contabilidad).
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AdRewardGrant>(e =>
        {
            e.Property(x => x.TransactionId).HasMaxLength(128);
            // Un aviso SSV repetido (AdMob reintenta) no da otra recompensa.
            e.HasIndex(x => x.TransactionId).IsUnique();
            // reward-life busca la recompensa pendiente más antigua del usuario.
            e.HasIndex(x => new { x.UserId, x.ConsumedAtUtc, x.CreatedAtUtc });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
