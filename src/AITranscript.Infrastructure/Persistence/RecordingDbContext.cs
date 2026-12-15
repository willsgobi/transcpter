using Microsoft.EntityFrameworkCore;

namespace AITranscript.Infrastructure.Persistence;

public sealed class RecordingDbContext(DbContextOptions<RecordingDbContext> options) : DbContext(options)
{
    internal DbSet<RecordingEntry> Sessions => Set<RecordingEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var session = modelBuilder.Entity<RecordingEntry>();
        session.ToTable("Sessions");
        session.HasKey(entry => entry.Id);
        session.Property(entry => entry.Id).ValueGeneratedNever();
        session.Property(entry => entry.SessionJson).IsRequired();
        session.HasIndex(entry => new { entry.IsDeleted, entry.StartedAtUtcTicks });
    }
}

internal sealed class RecordingEntry
{
    public Guid Id { get; set; }
    public long StartedAtUtcTicks { get; set; }
    public long? StoppedAtUtcTicks { get; set; }
    public bool Failed { get; set; }
    public int SegmentCount { get; set; }
    public bool IsDeleted { get; set; }
    public string SessionJson { get; set; } = string.Empty;
}
