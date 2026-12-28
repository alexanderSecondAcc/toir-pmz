using Microsoft.EntityFrameworkCore;

namespace Toir.ReportingService;

public class Report
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Type { get; set; } = "";
    public string Format { get; set; } = "";
    public DateOnly DateFrom { get; set; }
    public DateOnly DateTo { get; set; }
    public int? WorkshopId { get; set; }
    public string Status { get; set; } = "queued";
    public string? Data { get; set; }
    public byte[]? Content { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class ReportingDb(DbContextOptions<ReportingDb> options) : DbContext(options)
{
    public DbSet<Report> Reports => Set<Report>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("reporting");
        b.Entity<Report>().Property(r => r.CreatedAt).HasDefaultValueSql("now()");
        b.Entity<Report>().Property(r => r.Data).HasColumnType("jsonb");
    }
}
