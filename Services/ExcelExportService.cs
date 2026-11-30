using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Win32;
using StorageClient.Redesign.DTOs;
using System.Globalization;
using System.Windows;

namespace StorageClient.Redesign.Services;

public interface IExcelExportService
{
    Task ExportContainersToExcelAsync(IReadOnlyList<ContainerWithDetailDto> containers);
}

public sealed class ExcelExportService : IExcelExportService
{
    private const uint BodyStyle = 1;
    private const uint HeaderStyle = 2;
    private const uint NumericTextStyle = 3;

    public async Task ExportContainersToExcelAsync(IReadOnlyList<ContainerWithDetailDto> containers)
    {
        if (containers.Count == 0) return;

        var dialog = new SaveFileDialog
        {
            Title = "Экспорт контейнеров в Excel",
            Filter = "Книга Excel (*.xlsx)|*.xlsx",
            DefaultExt = ".xlsx",
            FileName = $"Контейнеры-{DateTime.Today:yyyy-MM-dd}.xlsx",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(Application.Current.MainWindow) != true) return;

        string path = dialog.FileName;
        await Task.Run(() =>
        {
            using var output = new MemoryStream();
            WriteWorkbook(output, containers);
            File.WriteAllBytes(path, output.ToArray());
        });
    }

    internal static void WriteWorkbook(Stream stream, IReadOnlyList<ContainerWithDetailDto> containers)
    {
        using var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        var styles = workbookPart.AddNewPart<WorkbookStylesPart>();
        styles.Stylesheet = CreateStylesheet();
        var sheetPart = workbookPart.AddNewPart<WorksheetPart>();
        workbookPart.Workbook = new Workbook(new BookViews(new WorkbookView()), new Sheets(new Sheet
        {
            Id = workbookPart.GetIdOfPart(sheetPart),
            SheetId = 1,
            Name = "Контейнеры"
        }));

        var columns = new Columns();
        double[] widths = [20, 20, 15, 10, 15, 30, 10, 15, 15, 20];
        for (uint index = 1; index <= widths.Length; index++)
        {
            columns.Append(new Column { Min = index, Max = index, Width = widths[index - 1], CustomWidth = true });
        }

        var data = new SheetData();
        string[] headers = ["Тип элемента", "Расположение", "Ячейка", "№", "Артикул",
            "Название элемента", "Кол-во", "Цена за шт.", "Сумма", "Дата создания"];
        AddRow(data, 1, headers.Select(value => TextCell(value, HeaderStyle)));

        uint rowIndex = 2;
        foreach (ContainerWithDetailDto container in containers)
        {
            bool hasPrice = decimal.TryParse(container.Price?.Trim().Replace(',', '.'), NumberStyles.Number,
                CultureInfo.InvariantCulture, out decimal price);
            AddRow(data, rowIndex,
            [
                TextCell(container.ElementType),
                TextCell(container.CellAddressName),
                TextCell(container.CellName),
                TextCell(container.Name?.ToString(), NumericTextStyle),
                TextCell(container.Article?.ToString()),
                TextCell(container.ElementName),
                TextCell(container.Count.ToString(), NumericTextStyle),
                hasPrice ? TextCell(FormatPrice(price), NumericTextStyle) : TextCell("-"),
                hasPrice ? TextCell(FormatPrice(price * container.Count), NumericTextStyle) : TextCell("-"),
                TextCell(container.DateAdded?.ToString("dd.MM.yyyy HH:mm"))
            ]);
            rowIndex++;
        }

        sheetPart.Worksheet = new Worksheet(columns, data);
    }

    private static void AddRow(SheetData data, uint index, IEnumerable<Cell> cells)
    {
        var row = new Row { RowIndex = index };
        char column = 'A';
        foreach (Cell cell in cells)
        {
            cell.CellReference = $"{column++}{index}";
            row.Append(cell);
        }
        data.Append(row);
    }

    private static string FormatPrice(decimal value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    // Match the donor workbook: exported cells are text, including prices and dates.
    private static Cell TextCell(string? text, uint style = BodyStyle) =>
        new(new CellValue(text ?? string.Empty)) { DataType = CellValues.String, StyleIndex = style };

    private static Stylesheet CreateStylesheet() => new(
        new Fonts(new Font(), new Font(new Bold())) { Count = 2 },
        new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
            new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
        new Borders(new Border(), new Border(
            new LeftBorder { Style = BorderStyleValues.Thin },
            new RightBorder { Style = BorderStyleValues.Thin },
            new TopBorder { Style = BorderStyleValues.Thin },
            new BottomBorder { Style = BorderStyleValues.Thin })) { Count = 2 },
        new CellStyleFormats(new CellFormat()) { Count = 1 },
        new CellFormats(new CellFormat { FormatId = 0 },
            new CellFormat { FormatId = 0, BorderId = 1, ApplyBorder = true },
            new CellFormat { FormatId = 0, FontId = 1, BorderId = 1, ApplyFont = true, ApplyBorder = true },
            new CellFormat { FormatId = 0, BorderId = 1, NumberFormatId = 1, ApplyBorder = true }) { Count = 4 },
        new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }) { Count = 1 });
}
