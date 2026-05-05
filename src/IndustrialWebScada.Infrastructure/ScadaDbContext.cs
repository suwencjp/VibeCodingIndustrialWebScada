using IndustrialWebScada.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace IndustrialWebScada.Infrastructure;

public class ScadaDbContext : DbContext
{
    public DbSet<HistoryRecord> HistoryRecords => Set<HistoryRecord>();
    public DbSet<AlarmRecord> AlarmRecords => Set<AlarmRecord>();

    public ScadaDbContext(DbContextOptions<ScadaDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HistoryRecord>(e =>
        {
            e.HasKey(h => h.Id);
            e.HasIndex(h => new { h.TagId, h.Timestamp });
            e.Property(h => h.TagId).HasMaxLength(200);
        });

        modelBuilder.Entity<AlarmRecord>(e =>
        {
            e.HasKey(a => a.Id);
            e.HasIndex(a => new { a.TagId, a.Timestamp });
            e.HasIndex(a => a.IsAcknowledged);
            e.Property(a => a.TagId).HasMaxLength(200);
            e.Property(a => a.RuleId).HasMaxLength(200);
            e.Property(a => a.Message).HasMaxLength(500);
            e.Property(a => a.AckUser).HasMaxLength(100);
        });
    }
}