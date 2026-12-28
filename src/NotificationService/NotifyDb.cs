using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.NotificationService;

public class Notification
{
    public int Id { get; set; }
    public Guid EventId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public int? EntityId { get; set; }
    public int? UserId { get; set; }
    public int? WorkshopId { get; set; }
    public int? BrigadeId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class NotificationRead
{
    public int NotificationId { get; set; }
    public int UserId { get; set; }
}

public class NotifyDb(DbContextOptions<NotifyDb> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationRead> Reads => Set<NotificationRead>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("notify");
        b.Entity<NotificationRead>().ToTable("notification_reads").HasKey(r => new { r.NotificationId, r.UserId });
    }
}

/// <summary>Кому видно уведомление: адресату, мастеру цеха, бригаде, остальным ролям всё.</summary>
public static class Audience
{
    public static IQueryable<Notification> VisibleTo(this IQueryable<Notification> q, ClaimsPrincipal user)
    {
        int? id = user.Id();
        int workshop = user.WorkshopId(), brigade = user.BrigadeId();
        q = q.Where(n => n.UserId == null || n.UserId == id);
        if (user.IsMaster()) return q.Where(n => n.UserId != null || n.WorkshopId == workshop);
        return user.IsBrigade() ? q.Where(n => n.UserId != null || n.BrigadeId == brigade) : q;
    }

    public static bool CanSee(this ClaimsPrincipal user, ToirEvent e) =>
        e.Type == ToirEvent.DataChanged
        || new[] { new Notification { UserId = e.UserId, WorkshopId = e.WorkshopId, BrigadeId = e.BrigadeId } }
            .AsQueryable().VisibleTo(user).Any();
}
