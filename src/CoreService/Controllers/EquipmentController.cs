using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService.Controllers;

[ApiController, Route("api/equipment"), Authorize]
public class EquipmentController(CoreDb db, EventBus bus) : ControllerBase
{
    private const string Editors = $"{Roles.Planners},{Roles.Master}";

    [HttpGet]
    public Task<Paged<EquipmentDto>> List(string? search, string? status, int? workshopId, int page = 1, int size = 100)
    {
        var q = db.Equipment.AsNoTracking().VisibleTo(User);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = Queries.LikePattern(search);
            q = q.Where(e => EF.Functions.ILike(e.InventoryNumber, p) || EF.Functions.ILike(e.Name, p) || EF.Functions.ILike(e.Model, p));
        }
        if (status is not null) q = q.Where(e => e.Status == status);
        if (workshopId is not null) q = q.Where(e => e.WorkshopId == workshopId);
        return q.OrderBy(e => e.InventoryNumber).ToDto().ToPagedAsync(page, size);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<EquipmentDto>> Get(int id) =>
        await db.Equipment.VisibleTo(User).Where(e => e.Id == id).ToDto().SingleOrDefaultAsync() is { } e ? e : NotFound();

    /// <summary>Поиск по инвентарному номеру из штрих-кода или QR-кода.</summary>
    [HttpGet("by-code/{code}")]
    public async Task<ActionResult<EquipmentDto>> ByCode(string code) =>
        await db.Equipment.VisibleTo(User).Where(e => e.InventoryNumber == code.Trim()).ToDto().SingleOrDefaultAsync() is { } e
            ? e : NotFound();

    [HttpPost, Authorize(Roles = Editors)]
    public async Task<ActionResult<EquipmentDto>> Create(EquipmentInput input)
    {
        var item = new Equipment();
        await ApplyAsync(item, input);
        db.Equipment.Add(item);
        await SaveAsync();
        return CreatedAtAction(nameof(Get), new { id = item.Id }, await DtoAsync(item.Id));
    }

    [HttpPut("{id:int}"), Authorize(Roles = Editors)]
    public async Task<ActionResult<EquipmentDto>> Update(int id, EquipmentInput input)
    {
        if (await db.Equipment.VisibleTo(User).SingleOrDefaultAsync(e => e.Id == id) is not { } item) return NotFound();
        await ApplyAsync(item, input);
        await SaveAsync();
        return await DtoAsync(id);
    }

    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Managers)]
    public async Task<IActionResult> Delete(int id)
    {
        if (await db.Equipment.FindAsync(id) is not { } item) return NotFound();
        db.Equipment.Remove(item);
        await SaveAsync();
        return NoContent();
    }

    /// <summary>Массовая загрузка из CSV/Excel. Ключ: инвентарный номер. Всё или ничего.</summary>
    [HttpPost("import"), Authorize(Roles = Editors)]
    public async Task<ImportResult> Import([FromBody] List<EquipmentInput> items)
    {
        if (items.Count is 0 or > 1000) throw new RuleException("В файле должно быть от 1 до 1000 строк", 400);
        int created = 0, updated = 0;
        foreach (var input in items)
        {
            var item = await db.Equipment.SingleOrDefaultAsync(e => e.InventoryNumber == input.InventoryNumber);
            if (item is null)
            {
                db.Equipment.Add(item = new Equipment());
                created++;
            }
            else
            {
                if (User.IsMaster() && item.WorkshopId != User.WorkshopId())
                    throw new RuleException($"{input.InventoryNumber} относится к другому цеху", 403);
                updated++;
            }
            await ApplyAsync(item, input);
        }
        await SaveAsync();
        return new ImportResult(created, updated);
    }

    private async Task ApplyAsync(Equipment item, EquipmentInput input)
    {
        if (User.IsMaster() && input.WorkshopId != User.WorkshopId()) throw new RuleException("Можно изменять оборудование только своего цеха", 403);
        if (input.CommissionedOn > DateOnly.FromDateTime(DateTime.Today)) throw new RuleException("Дата ввода не может быть в будущем", 400);
        if (item.Status != input.Status)
        {
            // статус «В ремонте» ставится и снимается заявками, вручную его менять нельзя
            var busy = item.Id != 0 && await db.Requests.AnyAsync(r => r.EquipmentId == item.Id
                && r.Status != RequestStatus.Closed && r.Status != RequestStatus.Cancelled
                && (r.Type == "emergency" || r.Status == RequestStatus.InProgress || r.Status == RequestStatus.Waiting));
            if (busy) throw new RuleException($"{item.InventoryNumber}: сначала закройте активную заявку");
            if (input.Status == "decommissioned" && !User.IsInRole(Roles.ChiefEngineer))
                throw new RuleException("Списывать оборудование может только главный инженер", 403);
        }
        item.InventoryNumber = input.InventoryNumber;
        item.Name = input.Name;
        item.Model = input.Model;
        item.CommissionedOn = input.CommissionedOn;
        item.Status = input.Status;
        item.WorkshopId = input.WorkshopId;
        item.IsCritical = input.IsCritical;
    }

    private Task<EquipmentDto> DtoAsync(int id) => db.Equipment.Where(e => e.Id == id).ToDto().SingleAsync();

    private async Task SaveAsync()
    {
        await db.SaveChangesAsync();
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, nameof(Equipment), ""));
    }
}
