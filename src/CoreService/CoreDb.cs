using Microsoft.EntityFrameworkCore;
using Toir.Contracts;

namespace Toir.CoreService;

public class Equipment
{
    public int Id { get; set; }
    public string InventoryNumber { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public DateOnly CommissionedOn { get; set; }
    public string Status { get; set; } = "active";
    public int WorkshopId { get; set; }
    public Workshop Workshop { get; set; } = null!;
    public bool IsCritical { get; set; }
}

public class ScheduleItem
{
    public int Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public string TypeCode { get; set; } = "";
    public DateOnly PlannedDate { get; set; }
    public int? BrigadeId { get; set; }
    public Brigade? Brigade { get; set; }
    public string Status { get; set; } = "planned";
    public DateTime? RemindedAt { get; set; }
}

public class Request
{
    public int Id { get; set; }
    public Guid? ClientId { get; set; }
    public string Number { get; set; } = "";
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public string Type { get; set; } = "";
    public string TypeCode { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Status { get; set; } = RequestStatus.New;
    public string Description { get; set; } = "";
    public string? Cause { get; set; }
    public int? BrigadeId { get; set; }
    public Brigade? Brigade { get; set; }
    public int? ScheduleId { get; set; }
    public string? Report { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string CreatedBy { get; set; } = "";
    public string ChangedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public class HistoryItem
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public string? OldStatus { get; set; }
    public string NewStatus { get; set; } = "";
    public string ChangedBy { get; set; } = "";
    public DateTime ChangedAt { get; set; }
}

public class Photo
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public string UploadedBy { get; set; } = "";
}

public class Writeoff
{
    public int Id { get; set; }
    public int RequestId { get; set; }
    public int MaterialId { get; set; }
    public Material Material { get; set; } = null!;
    public decimal Quantity { get; set; }
    public string Comment { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class CoreDb(DbContextOptions<CoreDb> options) : DbContext(options)
{
    public DbSet<Workshop> Workshops => Set<Workshop>();
    public DbSet<Brigade> Brigades => Set<Brigade>();
    public DbSet<MaintenanceType> MaintenanceTypes => Set<MaintenanceType>();
    public DbSet<MaintenanceNorm> MaintenanceNorms => Set<MaintenanceNorm>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<ScheduleItem> Schedule => Set<ScheduleItem>();
    public DbSet<Request> Requests => Set<Request>();
    public DbSet<HistoryItem> History => Set<HistoryItem>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<Writeoff> Writeoffs => Set<Writeoff>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("core");
        b.Entity<MaintenanceType>().HasKey(t => t.Code);
        b.Entity<HistoryItem>().ToTable("request_history");
        b.Entity<Photo>().ToTable("request_photos");
        b.Entity<Writeoff>().ToTable("material_writeoffs").Property(w => w.CreatedAt).HasDefaultValueSql("now()");
        b.Entity<Request>().Property(r => r.Number).ValueGeneratedOnAddOrUpdate();
        b.Entity<Request>().Property(r => r.CreatedAt).HasDefaultValueSql("now()");
    }
}
