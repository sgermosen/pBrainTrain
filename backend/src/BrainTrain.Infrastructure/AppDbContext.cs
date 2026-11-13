using BrainTrain.Domain;
using Microsoft.EntityFrameworkCore;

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
        TruncateTimestampsToMicroseconds();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TruncateTimestampsToMicroseconds();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// PostgreSQL guarda las fechas con precisión de microsegundos y .NET las lleva en décimas de
    /// microsegundo. Sin esto, la fecha que la API devuelve justo después de guardar (la que quedó en
    /// memoria) no coincidía con la misma fecha releída de la base: p. ej. el PremiumUntilUtc de una
    /// compra y el de su reintento idempotente diferían en menos de 1 µs. Por eso, antes de guardar,
    /// las fechas nuevas o modificadas se truncan a microsegundos en la entidad misma: memoria y base
    /// quedan idénticas, en PostgreSQL (producción) y en SQLite (dev/pruebas).
    /// </summary>
    private void TruncateTimestampsToMicroseconds()
    {
        foreach (var entry in ChangeTracker.Entries()) // incluye DetectChanges
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;
            foreach (var property in entry.Properties)
            {
                if (entry.State == EntityState.Modified && !property.IsModified)
                    continue;
                if (property.CurrentValue is DateTime value && value.Ticks % TimeSpan.TicksPerMicrosecond != 0)
                    property.CurrentValue = new DateTime(value.Ticks - value.Ticks % TimeSpan.TicksPerMicrosecond, value.Kind);
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<User>(e =>
        {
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
