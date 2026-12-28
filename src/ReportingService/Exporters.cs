using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Toir.Contracts;

namespace Toir.ReportingService;

public static class PdfExporter
{
    public static byte[] Export(ReportData data) => Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(1.5f, Unit.Centimetre);
        page.DefaultTextStyle(s => s.FontSize(9));
        page.Header().PaddingBottom(10).Column(c =>
        {
            c.Item().Text("АО «ПМЗ» · Система ТОиР").FontColor(Colors.Grey.Darken1);
            c.Item().Text(data.Title).FontSize(16).Bold();
            c.Item().Text($"Период: {data.Period}. {data.Workshop}");
        });
        page.Content().Column(col =>
        {
            col.Spacing(12);
            col.Item().Row(row =>
            {
                row.Spacing(8);
                foreach (var t in data.Totals)
                    row.RelativeItem().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(6).Column(c =>
                    {
                        c.Item().Text($"{t.Value:0.#}").FontSize(16).Bold();
                        c.Item().Text(t.Label);
                    });
            });
            foreach (var chart in data.Charts.Where(c => c.Items.Count > 0)) col.Item().ShowEntire().Element(e => Chart(e, chart));
            col.Item().Element(e => Table(e, data));
        });
        page.Footer().AlignRight().Text(t =>
        {
            t.Span($"Сформирован {DateTime.Now:dd.MM.yyyy HH:mm} · стр. ");
            t.CurrentPageNumber();
        });
    })).GeneratePdf();

    private static void Chart(IContainer container, ReportChart chart) => container.Column(c =>
    {
        c.Item().PaddingBottom(4).Text(chart.Title).FontSize(11).Bold();
        var max = Math.Max(chart.Items.Max(i => i.Value), 0.01m);
        foreach (var item in chart.Items)
            c.Item().PaddingVertical(1.5f).Row(row =>
            {
                row.RelativeItem(4).PaddingRight(6).AlignMiddle().Text(item.Label);
                row.RelativeItem(6).AlignMiddle().Row(bar =>
                {
                    var part = (float)(item.Value / max) * 80;
                    if (part > 0) bar.RelativeItem(part).Height(10).Background("#2563a8");
                    bar.RelativeItem(100 - part).PaddingLeft(4).Text($"{item.Value:0.#} {chart.Unit}");
                });
            });
    });

    private static void Table(IContainer container, ReportData data) => container.Table(table =>
    {
        // ширина столбца пропорциональна самому длинному значению
        table.ColumnsDefinition(c =>
        {
            for (var i = 0; i < data.Columns.Count; i++)
                c.RelativeColumn(Math.Clamp(data.Rows.Select(r => Cell(r[i]).Length).Append(data.Columns[i].Length).Max(), 7, 32));
        });
        table.Header(h =>
        {
            foreach (var name in data.Columns) h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(name).Bold();
        });
        foreach (var value in data.Rows.SelectMany(r => r))
        {
            var cell = table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3);
            (value is decimal ? cell.AlignRight() : cell).Text(Cell(value));
        }
    });

    private static string Cell(object? v) => v switch { null => "–", decimal d => d.ToString("0.##"), _ => v.ToString()! };
}

public static class XlsxExporter
{
    public static byte[] Export(ReportData data)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Данные");
        sheet.Cell(1, 1).SetValue(data.Title).Style.Font.SetBold().Font.SetFontSize(14);
        sheet.Cell(2, 1).SetValue($"Период: {data.Period}. {data.Workshop}");
        for (var c = 0; c < data.Columns.Count; c++)
        {
            sheet.Cell(4, c + 1).SetValue(data.Columns[c]).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray);
            sheet.Column(c + 1).Width = Math.Clamp(data.Rows.Select(r => r[c]?.ToString()?.Length ?? 0).Append(data.Columns[c].Length).Max() + 3, 10, 50);
            for (var r = 0; r < data.Rows.Count; r++) sheet.Cell(r + 5, c + 1).Value = XLCellValue.FromObject(data.Rows[r][c]);
        }
        sheet.Range(4, 1, 4 + data.Rows.Count, data.Columns.Count).SetAutoFilter();
        sheet.SheetView.FreezeRows(4);

        // сводка: графики сделаны гистограммами в ячейках
        var sum = book.AddWorksheet("Сводка");
        sum.Column(1).Width = 55;
        sum.Column(2).Width = 35;
        var row = 1;
        foreach (var t in data.Totals)
        {
            sum.Cell(row, 1).SetValue(t.Label);
            sum.Cell(row++, 2).SetValue(t.Value);
        }
        foreach (var chart in data.Charts.Where(x => x.Items.Count > 0))
        {
            row++;
            sum.Cell(row, 1).SetValue($"{chart.Title}, {chart.Unit}").Style.Font.SetBold();
            var first = ++row;
            foreach (var item in chart.Items)
            {
                sum.Cell(row, 1).SetValue(item.Label);
                sum.Cell(row++, 2).SetValue(item.Value);
            }
            sum.Range(first, 2, row - 1, 2).AddConditionalFormat().DataBar(XLColor.CornflowerBlue).LowestValue().HighestValue();
        }

        using var ms = new MemoryStream();
        book.SaveAs(ms);
        return ms.ToArray();
    }
}
