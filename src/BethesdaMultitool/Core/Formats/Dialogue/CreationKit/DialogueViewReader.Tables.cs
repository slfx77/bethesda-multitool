using System.Globalization;
using System.Xml.Linq;

namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

public static partial class DialogueViewReader
{
    private static Dictionary<string, XElement> ReadBrushes(XElement root)
    {
        var brushes = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var brush in Child(Child(root, "Resources") ?? new XElement("Resources"), "Brushes")?.Elements() ?? [])
        {
            if (brush.Attribute("Index")?.Value is not { } id) { continue; }
            if (!brushes.TryAdd(id, brush)) { throw new InvalidDataException("Duplicate diagram brush identity."); }
        }
        return brushes;
    }

    private static DialogueViewTable? ReadTable(XElement node, XElement? properties,
        IReadOnlyDictionary<string, XElement> brushes, string version, CancellationToken cancellationToken)
    {
        if (node.Attribute("Class")?.Value != "std:TableNode") { return null; }
        var rows = Child(node, "Rows")?.Elements().Where(item => item.Name.LocalName == "Row").ToArray();
        var columns = Child(node, "Columns")?.Elements().Where(item => item.Name.LocalName == "Column").ToArray();
        // Older/incomplete sidecars remain inspectable through Text and OriginalXml.
        if (rows is null || columns is null) { return null; }
        if (rows.Length is 0 or > 1024 || columns.Length is 0 or > 1024 || (long)rows.Length * columns.Length > 4096)
        {
            throw new InvalidDataException("Invalid or excessive dialogue-view table dimensions.");
        }
        var cells = Child(node, "Cells")?.Elements().Where(item => item.Name.LocalName == "Cell").ToArray() ?? [];
        if (cells.Length != rows.Length * columns.Length) { throw new InvalidDataException("Table cells do not match its rows and columns."); }
        var unknown = new HashSet<string>(StringComparer.Ordinal);
        if (version != "12") { unknown.Add("DiagramVersion=" + version); }
        var rowHeights = rows.Select(row => Dimension(Child(row, "Height")?.Value)).ToArray();
        var savedColumns = columns.Select(column => new DialogueViewColumn(Dimension(Child(column, "Width")?.Value),
            Child(column, "ColumnStyle")?.Value ?? string.Empty)).ToArray();
        foreach (var column in savedColumns)
        {
            if (column.Style != "0") { unknown.Add("ColumnStyle=" + column.Style); }
        }
        foreach (var row in rows)
        {
            if (Child(row, "Header")?.Value == "True" || Child(row, "Expanded")?.Value == "False") { unknown.Add("RowHeaderOrCollapse"); }
        }
        foreach (var name in new[] { "CellFrameStyle", "Style", "CustomDraw", "CellCustomDraw" })
        {
            if (Child(node, name)?.Value is { } value) { unknown.Add(name + "=" + value); }
        }
        if (Child(node, "Scrollable")?.Value == "True" || Child(node, "CurrentScrollRow")?.Value is { } scroll && scroll != "0")
        {
            unknown.Add("TableScrolling");
        }
        var tableBrush = ResolveBrush(Child(node, "Brush"), brushes, unknown);
        var foreground = Color(Child(node, "TextColor")?.Value ?? (properties is null ? null : Child(properties, "TextColor")?.Value), unknown);
        var parsedCells = new DialogueViewCell[cells.Length];
        for (var index = 0; index < cells.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cell = cells[index];
            var rowSpan = Span(Child(cell, "RowSpan")?.Value);
            var columnSpan = Span(Child(cell, "ColumnSpan")?.Value);
            if (rowSpan > rows.Length - index / columns.Length || columnSpan > columns.Length - index % columns.Length)
            {
                throw new InvalidDataException("Table cell span exceeds the authored grid.");
            }
            parsedCells[index] = new DialogueViewCell(Child(cell, "Text")?.Value ?? string.Empty, rowSpan, columnSpan,
                TextStyle(Child(cell, "TextFormat"), Color(Child(cell, "TextColor")?.Value, unknown) ?? foreground,
                    ResolveBrush(Child(cell, "Brush"), brushes, unknown) ?? tableBrush, unknown));
        }
        var font = Child(node, "Font") ?? (properties is null ? null : Child(properties, "Font"));
        var unit = font is null ? string.Empty : Child(font, "Unit")?.Value ?? string.Empty;
        if (unit != "0") { unknown.Add("FontUnit=" + unit); }
        if (font is not null && Child(font, "Strikeout")?.Value == "True") { unknown.Add("FontStrikeout"); }
        return new DialogueViewTable(Child(node, "Caption")?.Value ?? string.Empty,
            Dimension(Child(node, "CaptionHeight")?.Value), rowHeights, savedColumns, parsedCells,
            TextStyle(Child(node, "CaptionFormat"), Color(Child(node, "CaptionColor")?.Value, unknown) ?? foreground,
                ResolveBrush(Child(node, "CaptionBackBrush"), brushes, unknown) ?? tableBrush, unknown),
            new DialogueViewFont(font is null ? string.Empty : Child(font, "Name")?.Value ?? string.Empty,
                font is null ? 14 : Dimension(Child(font, "Size")?.Value, positive: true),
                IsTrue(font, "Bold"), IsTrue(font, "Italic"), IsTrue(font, "Underline"), unit),
            IsTrue(node, "EnableStyledText"), unknown.Order(StringComparer.Ordinal).ToArray());
    }

    private static DialogueViewTextStyle TextStyle(XElement? format, uint? foreground, uint? background, ISet<string> unknown)
    {
        var raw = format?.Attribute("XValue")?.Value ?? string.Empty;
        if (raw.Length != 0) { unknown.Add("TextFormat.XValue=" + raw); }
        return new DialogueViewTextStyle(Alignment(format, "Alignment", unknown), Alignment(format, "LineAlignment", unknown), foreground, background, raw);
    }

    private static int Alignment(XElement? format, string name, ISet<string> unknown)
    {
        var raw = format is null ? null : Child(format, name)?.Value;
        if (raw is null) { return 0; }
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 2) { return value; }
        unknown.Add(name + "=" + raw);
        return 0;
    }

    private static bool IsTrue(XElement? element, string name) => element is not null && Child(element, name)?.Value == "True";

    private static double Dimension(string? text, bool positive = false)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) ||
            value < 0 || positive && value == 0)
        {
            throw new InvalidDataException("Invalid table dimension.");
        }
        return value;
    }

    private static int Span(string? text)
    {
        if (text is null) { return 1; }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0) { return value; }
        throw new InvalidDataException("Invalid table cell span.");
    }

    private static uint? ResolveBrush(XElement? reference, IReadOnlyDictionary<string, XElement> brushes, ISet<string> unknown)
    {
        if (reference?.Attribute("Id")?.Value is not { } id) { return null; }
        if (brushes.TryGetValue(id, out var definition) && definition.Attribute("Type")?.Value == "Solid")
        {
            return Color(Child(definition, "Color")?.Value, unknown) ?? 0;
        }
        unknown.Add("Brush=" + id);
        return null;
    }

    private static uint? Color(string? text, ISet<string> unknown)
    {
        if (string.IsNullOrEmpty(text)) { return null; }
        if (text.Length == 9 && text[0] == '#' && uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var argb)) { return argb; }
        unknown.Add("Color=" + text);
        return null;
    }
}
