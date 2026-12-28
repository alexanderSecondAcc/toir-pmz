using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService.Controllers;

[ApiController, Route("api/schedule"), Authorize]
public class ScheduleController(CoreDb db, EventBus bus) : ControllerBase
{
    [HttpGet]
    public Task<List<ScheduleDto>> List(DateOnly? from, DateOnly? to, int? workshopId, string? status)
    {
        var q = db.Schedule.AsNoTracking().VisibleTo(User);
        if (from is not null) q = q.Where(s => s.PlannedDate >= from);
        if (to is not null) q = q.Where(s => s.PlannedDate <= to);
        if (workshopId is not null) q = q.Where(s => s.Equipment.WorkshopId == workshopId);
        if (status is not null) q = q.Where(s => s.Status == status);
        return q.OrderBy(s => s.PlannedDate).ToDto(db).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ScheduleDto>> Get(int id) =>
        await db.Schedule.VisibleTo(User).Where(s => s.Id == id).ToDto(db).SingleOrDefaultAsync() is { } s ? s : NotFound();

    [HttpPost, Authorize(Roles = Roles.Planners)]
    public async Task<ActionResult<ScheduleDto>> Create(ScheduleInput input)
    {
        var item = new ScheduleItem();
        Apply(item, input);
        db.Schedule.Add(item);
        await SaveAsync();
        return CreatedAtAction(nameof(Get), new { id = item.Id }, (await Get(item.Id)).Value);
    }

    [HttpPut("{id:int}"), Authorize(Roles = Roles.Planners)]
    public async Task<ActionResult<ScheduleDto>> Update(int id, ScheduleInput input)
    {
        var item = await FindPlannedAsync(id);
        Apply(item, input);
        item.RemindedAt = null;
        await SaveAsync();
        return await Get(id);
    }

    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Planners)]
    public async Task<IActionResult> Delete(int id)
    {
        db.Schedule.Remove(await FindPlannedAsync(id));
        await SaveAsync();
        return NoContent();
    }

    /// <summary>Создать плановую заявку по строке графика.</summary>
    [HttpPost("{id:int}/request"), Authorize(Roles = $"{Roles.Planners},{Roles.Master}")]
    public async Task<RequestDto> CreateRequest(int id)
    {
        var item = await FindPlannedAsync(id);
        var type = await db.MaintenanceTypes.SingleAsync(t => t.Code == item.TypeCode);
        var request = new Request
        {
            EquipmentId = item.EquipmentId, Type = "planned", TypeCode = item.TypeCode, Priority = "medium",
            Description = $"{type.Name} по графику на {item.PlannedDate:dd.MM.yyyy}. {type.Description}",
            BrigadeId = item.BrigadeId, ScheduleId = item.Id,
            Status = item.BrigadeId is null ? RequestStatus.New : RequestStatus.Assigned,
            CreatedBy = User.Name(), ChangedBy = User.Name()
        };
        item.Status = "in_work";
        db.Requests.Add(request);
        await db.SaveChangesAsync();
        var dto = await db.Requests.AsNoTracking().Where(r => r.Id == request.Id).ToDto().SingleAsync();
        await bus.PublishAsync(new ToirEvent("request.created", $"Плановая заявка {dto.Number}",
            $"{dto.InventoryNumber} {dto.Equipment}: {type.Name}", dto.Id, dto.WorkshopId, dto.BrigadeId));
        return dto;
    }

    private async Task<ScheduleItem> FindPlannedAsync(int id)
    {
        var item = await db.Schedule.VisibleTo(User).SingleOrDefaultAsync(s => s.Id == id) ?? throw new RuleException("Запись графика не найдена", 404);
        return item.Status == "planned" ? item : throw new RuleException("По этой записи уже создана заявка");
    }

    private static void Apply(ScheduleItem item, ScheduleInput input)
    {
        item.EquipmentId = input.EquipmentId;
        item.TypeCode = input.TypeCode;
        item.PlannedDate = input.PlannedDate;
        item.BrigadeId = input.BrigadeId;
    }

    private async Task SaveAsync()
    {
        await db.SaveChangesAsync();
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, "Schedule", ""));
    }
}
