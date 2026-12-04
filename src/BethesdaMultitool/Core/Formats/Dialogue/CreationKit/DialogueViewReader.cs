using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

/// <summary>Reads optional Creation Kit DialogueViews sidecars without modifying plugin records.</summary>
public static partial class DialogueViewReader
{
    private const long MaximumDocumentCharacters = 16 * 1024 * 1024;
    private const int MaximumDocuments = 4096;
    private const long MaximumCollectionBytes = 128L * 1024 * 1024;
    private static readonly Regex FormIdPattern = new(@"(?<![0-9A-Za-z])(?:0x)?([0-9A-Fa-f]{8})(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>Reads one XML diagram with external entities disabled and a bounded document size.</summary>
    /// <param name="input">The XML stream, retained by the caller.</param>
    /// <param name="source">The file or archive-entry identity for diagnostics.</param>
    /// <returns>The diagram, including uninterpreted original XML and unresolved links.</returns>
    public static DialogueViewDocument Read(Stream input, string source) => Read(input, source, CancellationToken.None);

    /// <summary>Reads one bounded diagram, observing cancellation without owning the input stream.</summary>
    /// <param name="input">The caller-owned XML stream.</param><param name="source">Its diagnostic identity.</param>
    /// <param name="cancellationToken">Cancels before reading and between parsed nodes and cells.</param>
    /// <returns>The captured diagram, independent of later pathname replacements.</returns>
    public static DialogueViewDocument Read(Stream input, string source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumDocumentCharacters,
            CloseInput = false
        });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        var root = document.Root;
        if (root is null || root.Name.LocalName != "Diagram")
        {
            throw new InvalidDataException("A DialogueViews sidecar must contain a Diagram root.");
        }

        var nodes = new List<DialogueViewNode>();
        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        var properties = Child(root, "Properties");
        var brushes = ReadBrushes(root);
        var tableCellCount = 0;
        foreach (var element in Child(root, "Nodes")?.Elements() ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.Name.LocalName != "Node") { continue; }
            var id = RequiredId(element);
            if (!nodeIds.Add(id)) { throw new InvalidDataException($"Duplicate diagram node ID: {id}"); }
            var tooltip = Child(element, "ToolTip")?.Value ?? string.Empty;
            var formIds = FormIdPattern.Matches(tooltip).Select(match =>
                uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).Distinct().ToArray();
            var text = string.Join(Environment.NewLine, element.Descendants()
                .Where(item => item.Name.LocalName is "Text" or "Caption")
                .Select(item => item.Value).Where(value => !string.IsNullOrWhiteSpace(value)));
            var bounds = ParseBounds(Child(element, "Bounds")?.Value);
            var table = ReadTable(element, properties, brushes, root.Attribute("Version")?.Value ?? string.Empty, cancellationToken);
            tableCellCount += table?.Cells.Count ?? 0;
            if (tableCellCount > 16384) { throw new InvalidDataException("Too many dialogue-view table cells."); }
            if (table is not null)
            {
                var width = bounds is not null && root.Attribute("Version")?.Value == "12" && table.Columns.All(column => column.Style == "0")
                    ? bounds.Width : table.Columns.Sum(column => column.Width);
                _ = table.PlaceCells(width);
            }
            nodes.Add(new DialogueViewNode(id, element.Attribute("Class")?.Value ?? string.Empty,
                text, tooltip, bounds, formIds)
            {
                Table = table, ShapeFillColorArgb = ReadShapeFillColor(element, brushes),
                ShapeStrokeColorArgb = element.Attribute("Class")?.Value == "std:ShapeNode" ? ReadStrokeColor(element) : null,
                ShapeTextColorArgb = element.Attribute("Class")?.Value == "std:ShapeNode" ? ReadArgbColor(Child(element, "TextColor")?.Value) : null,
                LabelText = element.Attribute("Class")?.Value == "std:ShapeNode" ? ReadLabelText(element, properties, allowStyledText: true) : null,
                ZIndex = ReadZIndex(element)
            });
        }

        var links = new List<DialogueViewLink>();
        var linkIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in Child(root, "Links")?.Elements() ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.Name.LocalName != "Link") { continue; }
            var id = RequiredId(element);
            if (!linkIds.Add(id)) { throw new InvalidDataException($"Duplicate diagram link ID: {id}"); }
            links.Add(new DialogueViewLink(id, Child(element, "Origin")?.Attribute("Id")?.Value,
                Child(element, "Destination")?.Attribute("Id")?.Value, Child(element, "Text")?.Value ?? string.Empty,
                Child(element, "Points")?.Elements().Where(point => point.Name.LocalName == "Point")
                    .Select(point => point.Value).ToArray() ?? [])
            {
                StrokeColorArgb = ReadStrokeColor(element), StrokeWidth = ReadStrokeWidth(element),
                ZIndex = ReadZIndex(element),
                LabelText = ReadLabelText(element, properties, allowStyledText: false)
            });
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new DialogueViewDocument(source, root.Attribute("Version")?.Value ?? string.Empty,
            nodes, links, document.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>Captures direct label text and the existing whole-font fallback without interpreting measurement or format enums.</summary>
    /// <param name="element">The source shape or link; descendants cannot supply its label or local styling.</param>
    /// <param name="properties">The current document's optional default font owner.</param>
    /// <param name="allowStyledText">True only for shapes, whose explicit local gate is supported.</param>
    /// <returns>Immutable label data; all unqualified typography remains in OriginalXml.</returns>
    private static DialogueViewLabelText ReadLabelText(XElement element, XElement? properties, bool allowStyledText)
    {
        // Match tables' whole-object font fallback; an incomplete local font is not a per-field overlay.
        var font = Child(element, "Font") ?? (properties is null ? null : Child(properties, "Font"));
        var family = font is null ? string.Empty : Child(font, "Name")?.Value ?? string.Empty;
        // Family names must not request packaged, local-file or external font resources.
        if (family.IndexOfAny([':', '/', '\\', '#']) >= 0) { family = string.Empty; }
        return new DialogueViewLabelText(Child(element, "Text")?.Value ?? string.Empty, family,
            IsTrue(font, "Bold"), IsTrue(font, "Italic"), IsTrue(font, "Underline"), IsTrue(font, "Strikeout"),
            allowStyledText && IsTrue(element, "EnableStyledText"));
    }

    /// <summary>Reads the observed nontransparent shape's explicit solid brush without guessing other styling policies.</summary>
    /// <param name="element">The original node with its own class, transparency and brush reference.</param>
    /// <param name="brushes">Only the current document's brush resource definitions.</param>
    /// <returns>The exact authored ARGB value, or null for the existing viewer fallback.</returns>
    private static uint? ReadShapeFillColor(XElement element, IReadOnlyDictionary<string, XElement> brushes)
    {
        if (element.Attribute("Class")?.Value != "std:ShapeNode" || Child(element, "Transparent")?.Value != "False" ||
            Child(element, "Brush")?.Attribute("Id")?.Value is not { } id || !brushes.TryGetValue(id, out var brush) ||
            brush.Name.LocalName != "Brush" || brush.Attribute("Type")?.Value != "Solid")
        {
            return null;
        }
        var color = Child(brush, "Color")?.Value;
        return color is { Length: 9 } && color[0] == '#' &&
            uint.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var argb)
                ? argb : null;
    }

    /// <summary>Retains an explicit stacking index without inferring order from identifiers or XML grouping.</summary>
    /// <param name="element">The node or link whose own optional ZIndex is read.</param>
    /// <returns>The invariant integer, or null when absent, malformed or outside the supported integer range.</returns>
    private static int? ReadZIndex(XElement element) =>
        int.TryParse(Child(element, "ZIndex")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            ? index : null;

    /// <summary>Reads only an explicit ARGB token; unsupported pen values do not invalidate an otherwise valid diagram.</summary>
    /// <param name="element">The original shape or link element whose own optional Pen/Color is inspected.</param>
    /// <returns>The authored channel bits, or null when the existing fallback must be retained.</returns>
    private static uint? ReadStrokeColor(XElement element)
    {
        var pen = Child(element, "Pen");
        return ReadArgbColor(pen is null ? null : Child(pen, "Color")?.Value);
    }

    /// <summary>Reads the link's own pen width when it is positive and representable by the drawing surface.</summary>
    private static double? ReadStrokeWidth(XElement element)
    {
        var pen = Child(element, "Pen");
        var text = pen is null ? null : Child(pen, "Width")?.Value;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var width) &&
               width is >= float.Epsilon and <= float.MaxValue ? width : null;
    }

    /// <summary>Preserves only explicit eight-digit ARGB values, including transparent colors.</summary>
    /// <param name="color">The unmodified source token.</param>
    /// <returns>The exact channel bits, or null for the existing viewer fallback.</returns>
    private static uint? ReadArgbColor(string? color) =>
        color is { Length: 9 } && color[0] == '#' &&
            uint.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var argb)
                ? argb : null;

    /// <summary>Reads one XML file, a selected folder, or DialogueViews entries in a ZIP sidecar.</summary>
    /// <param name="path">The file, folder, or ZIP path.</param>
    /// <param name="cancellationToken">Cancels between documents.</param>
    /// <returns>The diagrams in ordinal source-path order.</returns>
    public static IReadOnlyList<DialogueViewDocument> ReadPath(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var results = new List<DialogueViewDocument>();
        long collectionBytes = 0;
        if (Directory.Exists(path))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            var files = Directory.EnumerateFiles(path, "*", options)
                .Where(file => Path.GetExtension(file).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                .Take(MaximumDocuments + 1).Order(StringComparer.Ordinal).ToArray();
            if (files.Length > MaximumDocuments) { throw new InvalidDataException("Too many dialogue-view documents."); }
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = File.OpenRead(file);
                collectionBytes = CheckCollectionSize(collectionBytes, stream.Length);
                results.Add(Read(stream, file, cancellationToken));
            }
        }
        else if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entries = zip.Entries.Where(entry => IsDialogueViewEntry(entry.FullName))
                .OrderBy(entry => entry.FullName, StringComparer.Ordinal).Take(MaximumDocuments + 1).ToArray();
            if (entries.Length > MaximumDocuments) { throw new InvalidDataException("Too many dialogue-view documents."); }
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Length > MaximumDocumentCharacters * 4) { throw new InvalidDataException("Dialogue-view entry exceeds the size limit."); }
                collectionBytes = CheckCollectionSize(collectionBytes, entry.Length);
                using var stream = entry.Open();
                results.Add(Read(stream, path + "!/" + entry.FullName, cancellationToken));
            }
        }
        else
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            results.Add(Read(stream, path, cancellationToken));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return results;
    }

    /// <summary>Bounds retained XML across a folder or ZIP before parsing another document.</summary>
    private static long CheckCollectionSize(long current, long next)
    {
        if (next < 0 || next > MaximumCollectionBytes - current)
        {
            throw new InvalidDataException("Dialogue-view collection exceeds the 128 MiB size limit.");
        }
        return current + next;
    }

    /// <summary>Finds a direct child by local name, allowing namespace-qualified diagrams.</summary>
    private static XElement? Child(XElement parent, string name) => parent.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    /// <summary>Reads a required nonempty diagram-local identifier.</summary>
    private static string RequiredId(XElement element)
        => element.Attribute("Id")?.Value is { Length: > 0 } id ? id : throw new InvalidDataException("Diagram item has no ID.");

    /// <summary>Parses invariant finite geometry while retaining missing geometry as absent.</summary>
    private static DialogueViewBounds? ParseBounds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) { return null; }
        var parts = value.Split(',');
        if (parts.Length != 4) { throw new InvalidDataException("Invalid dialogue-view bounds."); }
        var numbers = new double[4];
        for (var index = 0; index < numbers.Length; index++)
        {
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index]) || !double.IsFinite(numbers[index]))
            {
                throw new InvalidDataException("Invalid dialogue-view coordinate.");
            }
        }

        if (numbers[2] < 0 || numbers[3] < 0) { throw new InvalidDataException("Dialogue-view dimensions cannot be negative."); }
        return new DialogueViewBounds(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>Matches root XML files or XML files inside a DialogueViews directory in a ZIP.</summary>
    private static bool IsDialogueViewEntry(string name)
    {
        var normalized = name.Replace('\\', '/');
        return normalized.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) &&
               (!normalized.Contains('/') || normalized.Split('/').Contains("DialogueViews", StringComparer.OrdinalIgnoreCase));
    }
}
