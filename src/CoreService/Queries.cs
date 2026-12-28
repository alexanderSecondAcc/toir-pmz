using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService;

/// <summary>Область видимости по роли и проекции в DTO. Все чтения идут через эти методы.</summary>
public static class Queries
{
    public static IQueryable<Equipment> VisibleTo(this IQueryable<Equipment> q, ClaimsPrincipal user)
    {
        var workshop = user.WorkshopId();
        return user.IsMaster() || user.IsBrigade() ? q.Where(e => e.WorkshopId == workshop) : q;
    }

    public static IQueryable<Request> VisibleTo(this IQueryable<Request> q, ClaimsPrincipal user)
    {
        int workshop = user.WorkshopId(), brigade = user.BrigadeId();
        if (user.IsMaster()) return q.Where(r => r.Equipment.WorkshopId == workshop);
        return user.IsBrigade() ? q.Where(r => r.BrigadeId == brigade) : q;
    }

    public static IQueryable<ScheduleItem> VisibleTo(this IQueryable<ScheduleItem> q, ClaimsPrincipal user)
    {
        int workshop = user.WorkshopId(), brigade = user.BrigadeId();
        if (user.IsMaster()) return q.Where(s => s.Equipment.WorkshopId == workshop);
        return user.IsBrigade() ? q.Where(s => s.BrigadeId == brigade) : q;
    }

    public static IQueryable<EquipmentDto> ToDto(this IQueryable<Equipment> q) => q.Select(e => new EquipmentDto(
        e.Id, e.InventoryNumber, e.Name, e.Model, e.CommissionedOn, e.Status, e.WorkshopId, e.Workshop.Name, e.IsCritical));

    public static IQueryable<RequestDto> ToDto(this IQueryable<Request> q) => q.Select(r => new RequestDto(
        r.Id, r.Number, r.EquipmentId, r.Equipment.InventoryNumber, r.Equipment.Name + " " + r.Equipment.Model,
        r.Equipment.WorkshopId, r.Equipment.Workshop.ShortName, r.Type, r.TypeCode, r.Priority, r.Status,
        r.Description, r.Cause, r.BrigadeId, r.Brigade!.Number, r.Report, r.Latitude, r.Longitude,
        r.CreatedBy, r.CreatedAt, r.StartedAt, r.CompletedAt, r.ClosedAt));

    public static IQueryable<ScheduleDto> ToDto(this IQueryable<ScheduleItem> q, CoreDb db) => q.Select(s => new ScheduleDto(
        s.Id, s.EquipmentId, s.Equipment.InventoryNumber, s.Equipment.Name + " " + s.Equipment.Model, s.Equipment.WorkshopId,
        s.TypeCode, s.PlannedDate, s.BrigadeId, s.Brigade!.Number, s.Status,
        db.Requests.Count(r => s.BrigadeId != null && r.BrigadeId == s.BrigadeId
            && (r.Status == RequestStatus.Assigned || r.Status == RequestStatus.InProgress || r.Status == RequestStatus.Waiting))));

    public static async Task<Paged<T>> ToPagedAsync<T>(this IQueryable<T> q, int page, int size)
    {
        size = Math.Clamp(size, 1, 500);
        var total = await q.CountAsync();
        return new Paged<T>(await q.Skip((Math.Max(page, 1) - 1) * size).Take(size).ToListAsync(), total);
    }

    /// <summary>Экранирует % и _ в пользовательском поиске.</summary>
    public static string LikePattern(string search) =>
        "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
