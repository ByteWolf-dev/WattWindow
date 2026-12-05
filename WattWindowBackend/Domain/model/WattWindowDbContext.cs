using Domain.model;
using Microsoft.EntityFrameworkCore;

namespace Domain;

public class WattWindowDbContext : DbContext
{
    public WattWindowDbContext(
        DbContextOptions<WattWindowDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users { get; set; }
    public DbSet<PriceSlot> PriceSlots { get; set; }
    public DbSet<SmartPlug> SmartPlugs { get; set; }
    public DbSet<Appliance> Appliances { get; set; }
    public DbSet<ScheduledRun> ScheduledRuns { get; set; }
    public DbSet<SwitchCommand> SwitchCommands { get; set; }
    public DbSet<Achievement> Achievements { get; set; }
    public DbSet<UserAchievement> UserAchievements { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureUsers(modelBuilder);
        ConfigurePriceSlots(modelBuilder);
        ConfigureSmartPlugs(modelBuilder);
        ConfigureAppliances(modelBuilder);
        ConfigureScheduledRuns(modelBuilder);
        ConfigureSwitchCommands(modelBuilder);
        ConfigureAchievements(modelBuilder);
        ConfigureUserAchievements(modelBuilder);
    }

    private static void ConfigureUsers(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<User>();

        entity.HasKey(u => u.Id);

        entity.HasIndex(u => u.Username)
            .IsUnique();

        entity.Property(u => u.Username)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(u => u.PasswordHash)
            .IsRequired();
    }

    private static void ConfigurePriceSlots(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<PriceSlot>();

        entity.HasKey(p => p.Id);

        entity.Property(p => p.Market)
            .HasMaxLength(10)
            .IsRequired();

        entity.Property(p => p.PriceEurPerMWh)
            .HasPrecision(18, 6);

        entity.HasIndex(p => new
        {
            p.Market,
            p.StartUtc
        }).IsUnique();

        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_PriceSlot_TimeRange",
                "\"EndUtc\" > \"StartUtc\"");
        });
    }

    private static void ConfigureSmartPlugs(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<SmartPlug>();

        entity.HasKey(s => s.Id);

        entity.Property(s => s.Name)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(s => s.CommandTopic)
            .IsRequired();

        entity.Property(s => s.StateTopic)
            .IsRequired();

        entity.HasIndex(s => s.CommandTopic)
            .IsUnique();

        entity.HasOne(s => s.User)
            .WithMany(u => u.SmartPlugs)
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        
        entity.HasIndex(p => p.CommandTopic)
            .IsUnique();

        entity.HasIndex(p => p.StateTopic)
            .IsUnique();
    }

    private static void ConfigureAppliances(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<Appliance>();

        entity.HasKey(a => a.Id);

        entity.Property(a => a.Name)
            .HasMaxLength(100)
            .IsRequired();

        entity.HasOne(a => a.User)
            .WithMany(u => u.Appliances)
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(a => a.SmartPlug)
            .WithMany(s => s.Appliances)
            .HasForeignKey(a => a.SmartPlugId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_Appliance_Runtime",
                "\"RuntimeMinutes\" > 0");

            t.HasCheckConstraint(
                "CK_Appliance_Power",
                "\"PowerWatts\" > 0");
        });
    }

    private static void ConfigureScheduledRuns(
        ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<ScheduledRun>();

        entity.HasKey(r => r.Id);

        entity.HasOne(r => r.Appliance)
            .WithMany(a => a.ScheduledRuns)
            .HasForeignKey(r => r.ApplianceId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(r => r.SmartPlug)
            .WithMany(s => s.ScheduledRuns)
            .HasForeignKey(r => r.SmartPlugId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property(r => r.Status)
            .HasConversion<string>()
            .HasMaxLength(30);

        entity.Property(r => r.EstimatedCostEur)
            .HasPrecision(18, 6);

        entity.Property(r => r.BaselineCostEur)
            .HasPrecision(18, 6);

        entity.HasIndex(r => new
        {
            r.ApplianceId,
            r.StartUtc
        });

        entity.HasIndex(r => new
        {
            r.Status,
            r.StartUtc
        });

        entity.HasIndex(r => new
        {
            r.SmartPlugId,
            r.StartUtc
        });

        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_ScheduledRun_TimeRange",
                "\"EndUtc\" > \"StartUtc\"");

            t.HasCheckConstraint(
                "CK_ScheduledRun_Runtime",
                "\"RuntimeMinutes\" > 0");

            t.HasCheckConstraint(
                "CK_ScheduledRun_Power",
                "\"PowerWatts\" > 0");
        });
    }

    private static void ConfigureSwitchCommands(
        ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<SwitchCommand>();

        entity.HasKey(c => c.Id);

        entity.HasOne(c => c.ScheduledRun)
            .WithMany(r => r.SwitchCommands)
            .HasForeignKey(c => c.ScheduledRunId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property(c => c.Action)
            .HasConversion<string>()
            .HasMaxLength(10);

        entity.Property(c => c.Status)
            .HasConversion<string>()
            .HasMaxLength(30);

        entity.HasIndex(c => new
        {
            c.ScheduledRunId,
            c.Action
        }).IsUnique();

        entity.HasIndex(c => new
        {
            c.Status,
            c.NextAttemptAtUtc
        });

        entity.HasIndex(c => new
        {
            c.Status,
            c.DueAtUtc
        });

        entity.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_SwitchCommand_AttemptCount",
                "\"AttemptCount\" >= 0");
        });
    }

    private static void ConfigureAchievements(
        ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<Achievement>();

        entity.HasKey(a => a.Id);

        entity.Property(a => a.Code)
            .HasMaxLength(50)
            .IsRequired();

        entity.Property(a => a.Name)
            .HasMaxLength(100)
            .IsRequired();

        entity.HasIndex(a => a.Code)
            .IsUnique();
    }

    private static void ConfigureUserAchievements(
        ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<UserAchievement>();

        entity.HasKey(ua => new
        {
            ua.UserId,
            ua.AchievementId
        });

        entity.HasOne(ua => ua.User)
            .WithMany(u => u.UserAchievements)
            .HasForeignKey(ua => ua.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(ua => ua.Achievement)
            .WithMany(a => a.UserAchievements)
            .HasForeignKey(ua => ua.AchievementId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}