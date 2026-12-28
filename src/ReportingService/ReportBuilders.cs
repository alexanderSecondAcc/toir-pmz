using Microsoft.EntityFrameworkCore;
using Toir.Contracts;

namespace Toir.ReportingService;

/// <summary>Стратегия: на каждый тип отчёта свой сборщик данных.</summary>
public interface IReportBuilder
{
    string Type { get; }
    Task<ReportData> BuildAsync(ReportingDb db, Report report, string workshop);
}

file static class Format
{
    public static string Period(Report r) => $"{r.DateFrom:dd.MM.yyyy} – {r.DateTo:dd.MM.yyyy}";

    public static List<ChartItem> SumBy<T>(this IEnumerable<T> rows, Func<T, string> key, Func<T, decimal> value, int top = 10) =>
        rows.GroupBy(key).Select(g => new ChartItem(g.Key, g.Sum(value))).OrderByDescending(x => x.Value).Take(top).ToList();
}

public class DowntimeReport : IReportBuilder
{
    private record Row(string Workshop, string InventoryNumber, string Equipment, string Reason, decimal Hours);

    public string Type => "downtime";

    private static string Reason(string code) => code switch
    {
        "planned" => "Плановое ТО", "emergency" => "Авария", "no_materials" => "Отсутствие материалов", _ => "Прочее"
    };

    public async Task<ReportData> BuildAsync(ReportingDb db, Report r, string workshop)
    {
        var rows = await db.Database.SqlQuery<Row>($"""
            SELECT workshop, inventory_number, equipment, reason, hours
            FROM core.report_downtime({r.DateFrom}, {r.DateTo}, {r.WorkshopId}) ORDER BY hours DESC, inventory_number
            """).ToListAsync();
        return new ReportData("Отчёт по простоям оборудования", Format.Period(r), workshop,
            [
                new("Общее время простоев, ч", rows.Sum(x => x.Hours)),
                new("Единиц оборудования с простоями", rows.Select(x => x.InventoryNumber).Distinct().Count())
            ],
            [
                new("Распределение по цехам", "ч", rows.SumBy(x => x.Workshop, x => x.Hours)),
                new("Топ-5 оборудования по простоям", "ч", rows.SumBy(x => $"{x.InventoryNumber} {x.Equipment}", x => x.Hours, 5)),
                new("Причины простоев", "ч", rows.SumBy(x => Reason(x.Reason), x => x.Hours))
            ],
            ["Цех", "Инв. номер", "Оборудование", "Причина", "Часы"],
            rows.ConvertAll(x => new List<object?> { x.Workshop, x.InventoryNumber, x.Equipment, Reason(x.Reason), x.Hours }));
    }
}

public class RequestsReport : IReportBuilder
{
    private record Row(string Number, string Workshop, string Equipment, string Type, string Status, string TypeCode,
        DateTime CreatedAt, decimal? Hours, decimal? NormMax);

    public string Type => "requests";

    public async Task<ReportData> BuildAsync(ReportingDb db, Report r, string workshop)
    {
        var rows = await db.Database.SqlQuery<Row>($"""
            SELECT q.number, w.name AS workshop, e.inventory_number || ' ' || e.name AS equipment, q.type,
                   q.status, q.type_code, q.created_at,
                   round(extract(epoch FROM q.completed_at - q.started_at) / 3600, 1) AS hours, n.hours_max AS norm_max
            FROM core.requests q
            JOIN core.equipment e ON e.id = q.equipment_id
            JOIN core.workshops w ON w.id = e.workshop_id
            LEFT JOIN core.maintenance_norms n ON n.model = e.model AND n.type_code = q.type_code
            WHERE q.created_at >= {r.DateFrom}::date::timestamptz AND q.created_at < ({r.DateTo}::date + 1)::timestamptz
              AND ({r.WorkshopId}::int IS NULL OR w.id = {r.WorkshopId})
            ORDER BY q.id
            """).ToListAsync();
        return new ReportData("Отчёт по заявкам", Format.Period(r), workshop,
            [
                new("Всего заявок", rows.Count),
                new("Аварийных", rows.Count(x => x.Type == "emergency")),
                new("Закрыто", rows.Count(x => x.Status == RequestStatus.Closed)),
                new("С превышением норматива времени", rows.Count(x => x.Hours > x.NormMax))
            ],
            [
                new("Заявки по цехам", "шт", rows.SumBy(x => x.Workshop, _ => 1)),
                new("Заявки по статусам", "шт", rows.SumBy(x => Labels.Of(x.Status), _ => 1)),
                new("Топ-5 оборудования по авариям", "шт", rows.Where(x => x.Type == "emergency").SumBy(x => x.Equipment, _ => 1, 5))
            ],
            ["Номер", "Дата", "Оборудование", "Тип", "Вид", "Статус", "Факт, ч", "Норма, ч"],
            rows.ConvertAll(x => new List<object?>
            {
                x.Number, x.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy"), x.Equipment, Labels.Of(x.Type), x.TypeCode,
                Labels.Of(x.Status), x.Hours, x.NormMax
            }));
    }
}

public class MaterialsReport : IReportBuilder
{
    private record Row(string Code, string Name, string Unit, string Workshop, decimal Quantity, decimal Stock, decimal MinStock);

    public string Type => "materials";

    public async Task<ReportData> BuildAsync(ReportingDb db, Report r, string workshop)
    {
        var rows = await db.Database.SqlQuery<Row>($"""
            SELECT m.code, m.name, m.unit, w.name AS workshop,
                   sum(x.quantity) AS quantity, m.stock, m.min_stock
            FROM core.material_writeoffs x
            JOIN core.materials m ON m.id = x.material_id
            JOIN core.requests q ON q.id = x.request_id
            JOIN core.equipment e ON e.id = q.equipment_id
            JOIN core.workshops w ON w.id = e.workshop_id
            WHERE x.created_at >= {r.DateFrom}::date::timestamptz AND x.created_at < ({r.DateTo}::date + 1)::timestamptz
              AND ({r.WorkshopId}::int IS NULL OR w.id = {r.WorkshopId})
            GROUP BY m.id, w.name ORDER BY m.code, w.name
            """).ToListAsync();
        return new ReportData("Отчёт по расходу материалов", Format.Period(r), workshop,
            [
                new("Позиций материалов", rows.Select(x => x.Code).Distinct().Count()),
                new("Из них с низким остатком", rows.Where(x => x.Stock <= x.MinStock).Select(x => x.Code).Distinct().Count())
            ],
            // единицы измерения разные, поэтому сравниваются доли от остатка, а не количества
            [new("Расход относительно запаса", "%", rows.GroupBy(x => x.Code)
                .Select(g => new ChartItem($"{g.Key} {g.First().Name}",
                    Math.Round(100 * g.Sum(x => x.Quantity) / Math.Max(g.Sum(x => x.Quantity) + g.First().Stock, 0.01m), 1)))
                .OrderByDescending(x => x.Value).Take(10).ToList())],
            ["Код", "Материал", "Цех", "Списано", "Ед.", "Остаток", "Минимум"],
            rows.ConvertAll(x => new List<object?> { x.Code, x.Name, x.Workshop, x.Quantity, x.Unit, x.Stock, x.MinStock }));
    }
}
