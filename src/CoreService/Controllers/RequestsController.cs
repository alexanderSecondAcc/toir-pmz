using System.Linq.Expressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Toir.Contracts;
using Toir.Shared;
using static Toir.Contracts.RequestStatus;

namespace Toir.CoreService.Controllers;

/// <summary>Заявки и их жизненный цикл. Допустимость переходов проверяет триггер request_check.</summary>
[ApiController, Route("api/requests"), Authorize]
public class RequestsController(CoreDb db, EventBus bus, IMemoryCache cache) : ControllerBase
{
    private const string Creators = $"{Roles.Planners},{Roles.Master},{Roles.Foreman},{Roles.Worker}";
    private const string Assigners = $"{Roles.Planners},{Roles.Master}";
    private const string Closers = $"{Roles.Managers},{Roles.Master}";
    private const long MaxPhotoSize = 5 * 1024 * 1024;

    [HttpGet]
    public Task<Paged<RequestDto>> List(string? search, string? status, string? type, string? priority, int? workshopId,
        int? brigadeId, int? equipmentId, DateOnly? from, DateOnly? to, bool openOnly = false,
        string sort = "created", bool desc = true, int page = 1, int size = 20)
    {
        var q = db.Requests.AsNoTracking().VisibleTo(User);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = Queries.LikePattern(search);
            q = q.Where(r => EF.Functions.ILike(r.Number, p) || EF.Functions.ILike(r.Description, p)
                || EF.Functions.ILike(r.Equipment.InventoryNumber, p)
                || EF.Functions.ILike(r.Equipment.Name + " " + r.Equipment.Model, p));
        }
        if (openOnly) q = q.Where(r => r.Status != Closed && r.Status != Cancelled);
        if (status is not null) q = q.Where(r => r.Status == status);
        if (type is not null) q = q.Where(r => r.Type == type);
        if (priority is not null) q = q.Where(r => r.Priority == priority);
        if (workshopId is not null) q = q.Where(r => r.Equipment.WorkshopId == workshopId);
        if (brigadeId is not null) q = q.Where(r => r.BrigadeId == brigadeId);
        if (equipmentId is not null) q = q.Where(r => r.EquipmentId == equipmentId);
        if (from is { } f) { var d = StartOf(f); q = q.Where(r => r.CreatedAt >= d); }
        if (to is { } t) { var d = StartOf(t.AddDays(1)); q = q.Where(r => r.CreatedAt < d); }

        Expression<Func<Request, object?>> key = sort switch
        {
            "equipment" => r => r.Equipment.InventoryNumber,
            "status" => r => r.Status,
            "priority" => r => r.Priority == "high" ? 3 : r.Priority == "medium" ? 2 : 1,
            _ => r => r.Id
        };
        q = desc ? q.OrderByDescending(key).ThenByDescending(r => r.Id) : q.OrderBy(key).ThenBy(r => r.Id);
        return q.ToDto().ToPagedAsync(page, size);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RequestDetailsDto>> Get(int id)
    {
        if (await db.Requests.AsNoTracking().VisibleTo(User).Where(r => r.Id == id).ToDto().SingleOrDefaultAsync() is not { } dto)
            return NotFound();
        var model = await db.Equipment.Where(e => e.Id == dto.EquipmentId).Select(e => e.Model).SingleAsync();
        var norm = await db.MaintenanceNorms.AsNoTracking().SingleOrDefaultAsync(n => n.Model == model && n.TypeCode == dto.TypeCode);
        return new RequestDetailsDto(dto, norm?.HoursMin, norm?.HoursMax,
            await db.History.Where(h => h.RequestId == id).OrderBy(h => h.Id)
                .Select(h => new HistoryDto(h.OldStatus, h.NewStatus, h.ChangedBy, h.ChangedAt)).ToListAsync(),
            await db.Writeoffs.Where(w => w.RequestId == id).OrderBy(w => w.Id)
                .Select(w => new WriteoffDto(w.Id, w.MaterialId, w.Material.Name, w.Material.Unit, w.Quantity, w.Comment, w.CreatedBy, w.CreatedAt)).ToListAsync(),
            await db.Photos.Where(p => p.RequestId == id).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync());
    }

    [HttpPost, Authorize(Roles = Creators)]
    public async Task<ActionResult<RequestDto>> Create(RequestInput input)
    {
        if (input.ClientId is { } clientId
            && await db.Requests.Where(r => r.ClientId == clientId).VisibleTo(User).ToDto().SingleOrDefaultAsync() is { } existing)
            return existing;

        var equipment = await db.Equipment.VisibleTo(User).SingleOrDefaultAsync(e => e.Id == input.EquipmentId)
            ?? throw new RuleException("Оборудование не найдено", 404);
        if (equipment.Status == "decommissioned") throw new RuleException("Оборудование списано");
        if (User.IsBrigade() && input.Type != "emergency") throw new RuleException("Бригада может создавать только аварийные заявки", 403);

        var brigadeId = User.IsBrigade() ? User.BrigadeId() : input.BrigadeId;
        if (brigadeId is not null) await CheckBrigadeAsync(brigadeId.Value);
        var request = new Request
        {
            ClientId = input.ClientId, EquipmentId = equipment.Id, Type = input.Type,
            TypeCode = input.TypeCode ?? (input.Type == "emergency" ? "TP" : "TO-1"),
            Priority = input.Priority, Description = input.Description, Cause = input.Cause, BrigadeId = brigadeId,
            Status = brigadeId is null ? New : Assigned,
            Latitude = input.Latitude, Longitude = input.Longitude, CreatedBy = User.Name(), ChangedBy = User.Name()
        };
        db.Requests.Add(request);
        await db.SaveChangesAsync();
        var dto = await DtoAsync(request.Id);
        await NotifyAsync("request.created", $"{Labels.Of(dto.Type)} заявка {dto.Number}", $"{dto.InventoryNumber} {dto.Equipment}: {dto.Description}", dto);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Roles = Assigners)]
    public async Task<ActionResult<RequestDto>> Update(int id, RequestEditInput input)
    {
        var r = await FindAsync(id);
        if (r.Status is Closed or Cancelled) throw new RuleException("Закрытую заявку изменить нельзя");
        r.Priority = input.Priority;
        r.Description = input.Description;
        r.Cause = input.Cause;
        await db.SaveChangesAsync();
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, nameof(Request), "", id));
        return await DtoAsync(id);
    }

    /// <summary>Удалить можно только отменённую заявку, по которой ничего не списано.</summary>
    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Managers)]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await FindAsync(id);
        if (r.Status != Cancelled) throw new RuleException("Удалить можно только отменённую заявку");
        db.Requests.Remove(r);
        await db.SaveChangesAsync();
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, nameof(Request), "", id));
        return NoContent();
    }

    [HttpPost("{id:int}/assign"), Authorize(Roles = Assigners)]
    public async Task<RequestDto> Assign(int id, AssignInput input)
    {
        await CheckBrigadeAsync(input.BrigadeId);
        return await MoveAsync(id, Assigned, r => r.BrigadeId = input.BrigadeId);
    }

    [HttpPost("{id:int}/start"), Authorize(Roles = $"{Roles.Foreman},{Roles.Worker}")]
    public Task<RequestDto> Start(int id) => MoveAsync(id, InProgress);

    /// <summary>Приостановить: нет материалов. Простой с этого момента учитывается по этой причине.</summary>
    [HttpPost("{id:int}/wait"), Authorize(Roles = $"{Roles.Foreman},{Roles.Master}")]
    public Task<RequestDto> Wait(int id) => MoveAsync(id, Waiting);

    [HttpPost("{id:int}/complete"), Authorize(Roles = Roles.Foreman)]
    public Task<RequestDto> Complete(int id, CompleteInput input) => MoveAsync(id, Done, r =>
    {
        var at = input.CompletedAt?.UtcDateTime;
        if (at > DateTime.UtcNow.AddMinutes(1) || at < r.StartedAt)
            throw new RuleException("Время завершения должно быть между началом работ и текущим моментом", 400);
        r.Report = input.Report;
        r.CompletedAt = at;
    });

    /// <summary>Вернуть выполненную заявку на доработку.</summary>
    [HttpPost("{id:int}/rework"), Authorize(Roles = Closers)]
    public async Task<RequestDto> Rework(int id)
    {
        if ((await FindAsync(id)).Status != Done) throw new RuleException("На доработку возвращается только выполненная заявка");
        return await MoveAsync(id, InProgress);
    }

    [HttpPost("{id:int}/cancel"), Authorize(Roles = Closers)]
    public Task<RequestDto> Cancel(int id) => MoveAsync(id, Cancelled);

    /// <summary>Закрыть заявку. Для планового ТО сразу назначается следующее.</summary>
    [HttpPost("{id:int}/close"), Authorize(Roles = Closers)]
    public async Task<CloseResult> Close(int id)
    {
        await FindAsync(id);
        var user = User.Name();
        var next = await db.Database.SqlQuery<DateOnly?>($"SELECT core.close_request({id}, {user}) AS \"Value\"").SingleAsync();
        await NotifyStatusAsync(await DtoAsync(id));
        return new CloseResult(next);
    }

    [HttpPost("{id:int}/writeoffs"), Authorize(Roles = $"{Roles.Master},{Roles.Foreman}")]
    public async Task<WriteoffResult> WriteOff(int id, WriteoffInput input)
    {
        await FindAsync(id);
        var user = User.Name();
        var result = await db.Database.SqlQuery<WriteoffResult>($"""
            SELECT writeoff_id, stock_left, is_low
            FROM core.write_off_material({id}, {input.MaterialId}, {input.Quantity}, {input.Comment}, {user}, {input.ClientId})
            """).SingleAsync();
        cache.Remove(nameof(Material));
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, nameof(Material), "", id));
        if (result.IsLow)
        {
            var m = await db.Materials.AsNoTracking().SingleAsync(x => x.Id == input.MaterialId);
            var dto = await DtoAsync(id);
            await bus.PublishAsync(new ToirEvent("material.low", "Низкий остаток материала",
                $"{m.Code} {m.Name}: осталось {result.StockLeft:0.##} {m.Unit}, минимум {m.MinStock:0.##}", m.Id, dto.WorkshopId, dto.BrigadeId));
        }
        return result;
    }

    [HttpPost("{id:int}/photos"), Authorize(Roles = Creators), RequestSizeLimit(MaxPhotoSize + 4096)]
    public async Task<ActionResult<int>> AddPhoto(int id, IFormFile file)
    {
        await FindAsync(id);
        if (file.Length is 0 or > MaxPhotoSize) throw new RuleException("Размер фото: до 5 МБ", 400);
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        // тип определяется по содержимому, заголовку клиента не доверяем
        var type = bytes switch
        {
            [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
            [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
            _ => throw new RuleException("Допустимы только JPEG и PNG", 400)
        };
        var photo = new Photo { RequestId = id, ContentType = type, Content = bytes, UploadedBy = User.Name() };
        db.Photos.Add(photo);
        await db.SaveChangesAsync();
        return photo.Id;
    }

    [HttpGet("{id:int}/photos/{photoId:int}")]
    public async Task<IActionResult> GetPhoto(int id, int photoId)
    {
        await FindAsync(id);
        var p = await db.Photos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == photoId && x.RequestId == id);
        return p is null ? NotFound() : File(p.Content, p.ContentType);
    }

    // ----- вспомогательное -----

    private static DateTime StartOf(DateOnly d) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

    private async Task<Request> FindAsync(int id) =>
        await db.Requests.VisibleTo(User).SingleOrDefaultAsync(r => r.Id == id) ?? throw new RuleException("Заявка не найдена", 404);

    private async Task CheckBrigadeAsync(int brigadeId)
    {
        var brigade = await db.Brigades.AsNoTracking().SingleOrDefaultAsync(b => b.Id == brigadeId)
            ?? throw new RuleException("Бригада не найдена", 404);
        if (User.IsMaster() && brigade.WorkshopId != User.WorkshopId())
            throw new RuleException("Мастер назначает только бригаду своего цеха", 403);
    }

    private async Task<RequestDto> MoveAsync(int id, string status, Action<Request>? change = null)
    {
        var r = await FindAsync(id);
        if (status == Assigned && r.Status is not (New or Assigned)) throw new RuleException("Работы уже начаты, сменить бригаду нельзя");
        change?.Invoke(r);
        r.Status = status;
        r.ChangedBy = User.Name();
        await db.SaveChangesAsync();
        var dto = await DtoAsync(id);
        await NotifyStatusAsync(dto);
        return dto;
    }

    private Task<RequestDto> DtoAsync(int id) => db.Requests.AsNoTracking().Where(r => r.Id == id).ToDto().SingleAsync();

    private Task NotifyStatusAsync(RequestDto r) =>
        NotifyAsync("request.status", $"{r.Number}: {Labels.Of(r.Status).ToLower()}", $"{r.InventoryNumber} {r.Equipment}", r);

    private Task NotifyAsync(string type, string title, string text, RequestDto r) =>
        bus.PublishAsync(new ToirEvent(type, title, text, r.Id, r.WorkshopId, r.BrigadeId));
}
