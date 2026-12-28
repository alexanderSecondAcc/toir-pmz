using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService.Controllers;

/// <summary>CRUD справочника (Template Method). Списки кэшируются и сбрасываются при изменении.</summary>
[ApiController, Authorize]
public abstract class ReferenceController<T, TKey>(CoreDb db, IMemoryCache cache, EventBus bus) : ControllerBase where T : class
{
    private static string CacheKey => typeof(T).Name;

    protected abstract IQueryable<T> Sort(IQueryable<T> q);
    protected abstract TKey KeyOf(T item);
    protected abstract void SetKey(T item, TKey key);

    [HttpGet]
    public async Task<List<T>> List() => (await cache.GetOrCreateAsync(CacheKey, e =>
    {
        e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
        return Sort(db.Set<T>().AsNoTracking()).ToListAsync();
    }))!;

    [HttpGet("{id}")]
    public async Task<ActionResult<T>> Get(TKey id) => await db.Set<T>().FindAsync(id) is { } item ? item : NotFound();

    [HttpPost, Authorize(Roles = Roles.References)]
    public async Task<ActionResult<T>> Create(T item)
    {
        if (typeof(TKey) == typeof(int)) SetKey(item, default!);
        db.Add(item);
        await SaveAsync();
        return CreatedAtAction(nameof(Get), new { id = KeyOf(item) }, item);
    }

    [HttpPut("{id}"), Authorize(Roles = Roles.References)]
    public async Task<ActionResult<T>> Update(TKey id, T item)
    {
        if (await db.Set<T>().FindAsync(id) is not { } old) return NotFound();
        SetKey(item, id);
        db.Entry(old).CurrentValues.SetValues(item);
        await SaveAsync();
        return old;
    }

    [HttpDelete("{id}"), Authorize(Roles = Roles.References)]
    public async Task<IActionResult> Delete(TKey id)
    {
        if (await db.Set<T>().FindAsync(id) is not { } old) return NotFound();
        db.Remove(old);
        await SaveAsync();
        return NoContent();
    }

    private async Task SaveAsync()
    {
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
        await bus.PublishAsync(new ToirEvent(ToirEvent.DataChanged, CacheKey, ""));
    }
}

public abstract class ReferenceController<T>(CoreDb db, IMemoryCache cache, EventBus bus)
    : ReferenceController<T, int>(db, cache, bus) where T : class, IEntity
{
    protected override IQueryable<T> Sort(IQueryable<T> q) => q.OrderBy(x => x.Id);
    protected override int KeyOf(T item) => item.Id;
    protected override void SetKey(T item, int key) => item.Id = key;
}

[Route("api/workshops")]
public class WorkshopsController(CoreDb db, IMemoryCache c, EventBus b) : ReferenceController<Workshop>(db, c, b);

[Route("api/brigades")]
public class BrigadesController(CoreDb db, IMemoryCache c, EventBus b) : ReferenceController<Brigade>(db, c, b);

[Route("api/norms")]
public class NormsController(CoreDb db, IMemoryCache c, EventBus b) : ReferenceController<MaintenanceNorm>(db, c, b);

[Route("api/materials")]
public class MaterialsController(CoreDb db, IMemoryCache c, EventBus b) : ReferenceController<Material>(db, c, b);

[Route("api/maintenance-types")]
public class MaintenanceTypesController(CoreDb db, IMemoryCache c, EventBus b) : ReferenceController<MaintenanceType, string>(db, c, b)
{
    protected override IQueryable<MaintenanceType> Sort(IQueryable<MaintenanceType> q) => q.OrderBy(x => x.Code);
    protected override string KeyOf(MaintenanceType item) => item.Code;
    protected override void SetKey(MaintenanceType item, string key) => item.Code = key;
}
