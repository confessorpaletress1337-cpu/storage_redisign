using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using StorageClient.Redesign.DTOs;
using System.Globalization;

namespace StorageClient.Redesign.Services;

public interface IGenerateWordService
{
    byte[] GenerateIssueDocument(ContainerWithDetailDto container, int count, DateTime date);
}

public sealed class GenerateWordService : IGenerateWordService
{
    private static readonly string[] Headers =
    [
        "№ п/п", "Наименование", "Элемент на плате", "Номенклатурный номер", "Кол-во к выдаче, шт.", "Примечание"
    ];

    public byte[] GenerateIssueDocument(ContainerWithDetailDto container, int count, DateTime date)
    {
        if (count < 1 || count > container.Count)
            throw new ArgumentOutOfRangeException(nameof(count), $"Укажите целое количество от 1 до {container.Count}.");

        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var mainPart = document.AddMainDocumentPart();
            var body = new Body(
                CreateParagraph("Заявка №", "32", centered: true, bold: true, underline: true),
                CreateParagraph("на выдачу комплектующих изделий и элементов для", "28", centered: true),
                CreateParagraph("____________________", "28", centered: true, underline: true, after: "200"),
                CreateTable(container, count),
                new Paragraph(),
                new Paragraph());

            var dateText = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + "г.";
            body.Append(
                CreateParagraph($"РАЗРАБОТАЛ ________________________________________________  Дата {dateText}"),
                CreateParagraph($"СОГЛАСОВАНО ______________________________________________ Дата {dateText}"),
                CreateParagraph($"ВЫДАЛ ______________________________________________________ Дата {dateText}"),
                CreateParagraph($"ПОЛУЧИЛ ___________________________________________________  Дата {dateText}"));

            mainPart.Document = new Document(body);
            mainPart.Document.Save();
        }

        return stream.ToArray();
    }

    private static Table CreateTable(ContainerWithDetailDto container, int count)
    {
        var properties = new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                SetBorder(new TopBorder()), SetBorder(new LeftBorder()), SetBorder(new BottomBorder()),
                SetBorder(new RightBorder()), SetBorder(new InsideHorizontalBorder()), SetBorder(new InsideVerticalBorder())));
        var grid = new TableGrid("500 1500 1000 1000 500 1000".Split(' ')
            .Select(width => new GridColumn { Width = width }));
        string number = container.Name?.ToString(CultureInfo.InvariantCulture) ?? "—";
        return new Table(properties, grid,
            CreateRow(Headers, isHeader: true),
            CreateRow(["1", container.ElementName ?? "—", "—", $"{number}/{container.CellName ?? "—"}",
                count.ToString(CultureInfo.InvariantCulture), container.ElementSubtype ?? "—"]));
    }

    private static BorderType SetBorder(BorderType border)
    {
        border.Val = BorderValues.Single;
        border.Size = 1U;
        border.Color = "000000";
        return border;
    }

    private static TableRow CreateRow(IEnumerable<string> values, bool isHeader = false)
    {
        var row = new TableRow();
        if (isHeader) row.Append(new TableRowProperties(new TableHeader()));
        foreach (string value in values)
        {
            var margin = new TableCellMargin(
                new TopMargin { Width = "50", Type = TableWidthUnitValues.Dxa },
                new LeftMargin { Width = "100", Type = TableWidthUnitValues.Dxa },
                new BottomMargin { Width = "50", Type = TableWidthUnitValues.Dxa },
                new RightMargin { Width = "100", Type = TableWidthUnitValues.Dxa });
            row.Append(new TableCell(new TableCellProperties(margin),
                CreateParagraph(value, centered: true, bold: isHeader)));
        }
        return row;
    }

    private static Paragraph CreateParagraph(string text, string size = "24", bool centered = false,
        bool bold = false, bool underline = false, string? after = null)
    {
        var runProperties = new RunProperties(new RunFonts
        {
            Ascii = "Times New Roman", HighAnsi = "Times New Roman", ComplexScript = "Times New Roman"
        });
        if (bold) runProperties.Append(new Bold());
        runProperties.Append(new FontSize { Val = size });
        if (underline) runProperties.Append(new Underline { Val = UnderlineValues.Single });

        var paragraph = new Paragraph();
        if (centered || after is not null)
        {
            var properties = new ParagraphProperties();
            if (after is not null) properties.Append(new SpacingBetweenLines { After = after });
            if (centered) properties.Append(new Justification { Val = JustificationValues.Center });
            paragraph.Append(properties);
        }
        paragraph.Append(new Run(runProperties, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
        return paragraph;
    }
}
