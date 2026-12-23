using System.Text.Json;
using Asterion.Configuration;
using Asterion.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Logging;
using Serilog;
using Array = Asterion.Database.Models.Array;

namespace Asterion.Database;

public class DataContext : DbContext
{
    public DataContext()
    {
    }

    public DataContext(DbContextOptions<DataContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Guild> Guilds { get; set; } = null!;
    public virtual DbSet<ModrinthProject> ModrinthProjects { get; set; } = null!;
    public virtual DbSet<Array> Arrays { get; set; } = null!;
    public virtual DbSet<ModrinthEntry> ModrinthEntries { get; set; } = null!;
    public virtual DbSet<GuildSettings> GuildSettings { get; set; } = null!;
    public virtual DbSet<HourlyProjectStats> HourlyProjectStats { get; set; } = null!;
    public virtual DbSet<DailyProjectStats> DailyProjectStats { get; set; } = null!;
    public virtual DbSet<PendingNotification> PendingNotifications { get; set; } = null!;
    public virtual DbSet<ModrinthFollow> ModrinthFollows { get; set; } = null!;
    public virtual DbSet<FollowProject> FollowProjects { get; set; } = null!;
    public virtual DbSet<ChannelSettings> ChannelSettings { get; set; } = null!;
    public virtual DbSet<SentMessage> SentMessages { get; set; } = null!;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (optionsBuilder.IsConfigured) return;

        optionsBuilder.UseSqlite($"DataSource={DataPaths.Database}");
        optionsBuilder.LogTo(Log.Logger.Error, LogLevel.Error);

        // Disables DbContext initialized messages
        optionsBuilder.ConfigureWarnings(warnings => warnings
            .Ignore(CoreEventId.ContextInitialized));

#if DEBUG
        optionsBuilder.EnableSensitiveDataLogging();
#endif
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Guild>().Property(p => p.Active).HasDefaultValue(true);
        modelBuilder.Entity<GuildSettings>().Property(p => p.RemoveOnLeave).HasDefaultValue(true);
        modelBuilder.Entity<GuildSettings>().Property(p => p.ShowChannelSelection).HasDefaultValue(true);
        modelBuilder.Entity<GuildSettings>().Property(p => p.CheckMessagesForModrinthLink).HasDefaultValue(false);
        modelBuilder.Entity<GuildSettings>().Property(p => p.ShowSubscribeButton).HasDefaultValue(true);
        modelBuilder.Entity<GuildSettings>().Property(p => p.MessageStyle).HasDefaultValue(MessageStyle.Full);
        modelBuilder.Entity<GuildSettings>().Property(p => p.ChangelogStyle).HasDefaultValue(ChangelogStyle.PlainText);
        modelBuilder.Entity<GuildSettings>().Property(p => p.ChangeLogMaxLength).HasDefaultValue(2000);
        modelBuilder.Entity<GuildSettings>().Property(p => p.DefaultReleaseFilter)
            .HasDefaultValue(Models.GuildSettings.AllReleaseTypes)
            .HasSentinel((ReleaseType)0);
        modelBuilder.Entity<GuildSettings>().Ignore(p => p.DefaultLoaderFilter);
        modelBuilder.Entity<GuildSettings>().Ignore(p => p.DefaultGameVersionFilter);

        // Ignore the LoaderFilter and GameVersionFilter properties
        modelBuilder.Entity<ModrinthEntry>()
            .Ignore(e => e.LoaderFilter);
        modelBuilder.Entity<ModrinthEntry>()
            .Ignore(e => e.GameVersionFilter);

        // A guild can subscribe to a project only once
        modelBuilder.Entity<ModrinthEntry>()
            .HasIndex(e => new { e.GuildId, e.ProjectId })
            .IsUnique();

        modelBuilder.Entity<ModrinthFollow>()
            .Ignore(f => f.LoaderFilter);
        modelBuilder.Entity<ModrinthFollow>()
            .Ignore(f => f.GameVersionFilter);

        modelBuilder.Entity<ChannelSettings>(e =>
        {
            e.Ignore(c => c.LoaderFilter);
            e.Ignore(c => c.GameVersionFilter);
            e.Ignore(c => c.HasFilters);
            // One row per channel; also used to find the rows of a guild
            e.HasIndex(c => new { c.GuildId, c.ChannelId }).IsUnique();
            e.HasIndex(c => c.ChannelId);
            e.HasIndex(c => new { c.GuildId, c.ParentChannelId });
        });

        modelBuilder.Entity<SentMessage>(e =>
        {
            // Used to find the older update messages of a project in a channel
            e.HasIndex(m => new { m.ChannelId, m.ProjectId });
            e.HasIndex(m => m.GuildId);
            e.HasIndex(m => m.SentAt);
        });

        // A guild can follow a target only once
        modelBuilder.Entity<ModrinthFollow>()
            .HasIndex(f => new { f.GuildId, f.TargetType, f.TargetId })
            .IsUnique();

        // Used by the sync to group follows of the same target
        modelBuilder.Entity<ModrinthFollow>()
            .HasIndex(f => new { f.TargetType, f.TargetId });

        modelBuilder.Entity<FollowProject>()
            .HasKey(fp => new { fp.FollowId, fp.ProjectId });

        modelBuilder.Entity<FollowProject>()
            .HasOne(fp => fp.Follow)
            .WithMany(f => f.Projects)
            .HasForeignKey(fp => fp.FollowId)
            .OnDelete(DeleteBehavior.Cascade);

        // Used by update detection to find follows of a project
        modelBuilder.Entity<FollowProject>()
            .HasIndex(fp => fp.ProjectId);

        // Buckets are stored as unix seconds, a lot smaller than the default TEXT dates
        var unixSeconds = new ValueConverter<DateTime, long>(
            v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)).ToUnixTimeSeconds(),
            v => DateTimeOffset.FromUnixTimeSeconds(v).UtcDateTime);

        // The key serves the chart range queries, the bucket index the per-poll lookup and the retention delete
        modelBuilder.Entity<HourlyProjectStats>(e =>
        {
            e.HasKey(s => new { s.ProjectId, s.Hour });
            e.HasIndex(s => s.Hour);
            e.Property(s => s.Hour).HasConversion(unixSeconds);
            e.HasOne<ModrinthProject>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DailyProjectStats>(e =>
        {
            e.HasKey(s => new { s.ProjectId, s.Day });
            e.HasIndex(s => s.Day);
            e.Property(s => s.Day).HasConversion(unixSeconds);
            e.HasOne<ModrinthProject>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PendingNotification>()
            .HasOne(p => p.Entry)
            .WithMany()
            .HasForeignKey(p => p.EntryId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PendingNotification>()
            .HasOne(p => p.Follow)
            .WithMany()
            .HasForeignKey(p => p.FollowId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PendingNotification>()
            .ToTable(t => t.HasCheckConstraint("CK_PendingNotifications_Target",
                "(\"EntryId\" IS NOT NULL) <> (\"FollowId\" IS NOT NULL)"));

        // Used by the dispatch poll to find due notifications
        modelBuilder.Entity<PendingNotification>()
            .HasIndex(p => new { p.Status, p.NextRetryAt });

        // Used by the maintenance purge of old terminal-status rows
        modelBuilder.Entity<PendingNotification>()
            .HasIndex(p => new { p.Status, p.LastAttemptAt });
    }

}