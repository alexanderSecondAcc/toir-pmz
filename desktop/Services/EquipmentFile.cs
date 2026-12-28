using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Toir.Contracts;

namespace Toir.Desktop.Services;

/// <summary>Обмен списком оборудования через CSV (разделитель «;») и Excel.</summary>
public static class EquipmentFile
{
    private static readonly string[] Header = ["Инв. номер", "Наименование", "Модель", "Дата ввода", "Статус", "Цех", "Критическое"];
    private static readonly string[] Statuses = ["active", "repair", "idle", "decommissioned"];

    public static void Export(string path, IEnumerable<EquipmentDto> items)
    {
        var rows = items.Select(e => new[]
        {
            e.InventoryNumber, e.Name, e.Model, e.CommissionedOn.ToString("dd.MM.yyyy"),
            Labels.Of(e.Status), e.WorkshopId.ToString(), e.IsCritical ? "да" : "нет"
        }).Prepend(Header).ToList();

        if (IsExcel(path))
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Оборудование");
            for (var r = 0; r < rows.Count; r++)
                for (var c = 0; c < Header.Length; c++) sheet.Cell(r + 1, c + 1).SetValue(rows[r][c]);
            sheet.Row(1).Style.Font.SetBold();
            sheet.Columns().AdjustToContents();
            book.SaveAs(path);
        }
        // BOM нужен, чтобы Excel правильно открыл кириллицу
        else File.WriteAllLines(path, rows.Select(r => string.Join(';', r.Select(Quote))), new UTF8Encoding(true));
    }

    public static List<EquipmentInput> Import(string path)
    {
        var rows = IsExcel(path) ? ReadExcel(path) : File.ReadAllLines(path).Select(ParseLine);
        return rows.Select((cells, i) => (cells, line: i + 1)).Skip(1).Where(x => x.cells.Any(c => c != "")).Select(x => Parse(x.cells, x.line)).ToList();
    }

    private static EquipmentInput Parse(string[] c, int line)
    {
        if (c.Length < Header.Length) throw new FormatException($"Строка {line}: ожидается столбцов: {Header.Length}");
        if (!DateOnly.TryParseExact(c[3], "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new FormatException($"Строка {line}: дата «{c[3]}» не в формате ДД.ММ.ГГГГ");
        if (!int.TryParse(c[5], out var workshop)) throw new FormatException($"Строка {line}: цех указывается номером");
        var status = Statuses.FirstOrDefault(s => string.Equals(Labels.Of(s), c[4], StringComparison.OrdinalIgnoreCase))
            ?? throw new FormatException($"Строка {line}: неизвестный статус «{c[4]}»");
        return new EquipmentInput(c[0], c[1], c[2], date, status, workshop, c[6].Equals("да", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string[]> ReadExcel(string path)
    {
        using var book = new XLWorkbook(path);
        var sheet = book.Worksheet(1);
        return Enumerable.Range(1, sheet.LastRowUsed()?.RowNumber() ?? 0)
            .Select(r => Enumerable.Range(1, Header.Length).Select(c =>
            {
                var cell = sheet.Cell(r, c);
                return cell.DataType == XLDataType.DateTime ? cell.GetDateTime().ToString("dd.MM.yyyy") : cell.GetString().Trim();
            }).ToArray()).ToList();
    }

    private static bool IsExcel(string path) => Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);

    private static string Quote(string s)
    {
        if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;   // не даём Excel выполнить значение как формулу
        return s.IndexOfAny([';', '"', '\n']) < 0 ? s : $"\"{s.Replace("\"", "\"\"")}\"";
    }

    private static string[] ParseLine(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
            else if (c == '"') quoted = !quoted;
            else if (c == ';' && !quoted) { cells.Add(cell.ToString().Trim()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString().Trim());
        return [.. cells];
    }
}
