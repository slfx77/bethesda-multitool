using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dialogue;

/// <summary>Checks sidecar identity, preservation, malformed-input rejection, and archive selection.</summary>
public sealed class DialogueViewReaderTests
{
    private const string Diagram = """
        <Diagram Version="12"><Nodes>
          <Node Id="a" Class="std:TableNode"><Bounds>1, 2, 300, 120</Bounds>
            <ToolTip>0x01031459 extra 0000ABCD</ToolTip><Text>Authored text</Text>
            <Cells><Cell><Text>Cell text</Text></Cell></Cells><Unknown><Value>retained</Value></Unknown>
          </Node>
        </Nodes><Links><Link Id="edge"><Origin Id="a"/><Destination Id="absent"/>
          <Points><Point>1, 2</Point><Point>5, 6</Point></Points></Link></Links></Diagram>
        """;

    /// <summary>Retains diagram IDs and stale edges independently of parsed potential FormIDs.</summary>
    [Fact]
    public void ReadsLayoutCellTextAndUnresolvedLinksWithoutInventingRecords()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Diagram));
        var document = DialogueViewReader.Read(stream, "test.xml");
        var node = Assert.Single(document.Nodes);
        Assert.Equal("a", node.Id);
        Assert.Equal(new DialogueViewBounds(1, 2, 300, 120), node.Bounds);
        Assert.Contains("Cell text", node.Text, StringComparison.Ordinal);
        Assert.Equal(new uint[] { 0x01031459, 0x0000ABCD }, node.FormIds);
        Assert.Equal("absent", Assert.Single(document.Links).DestinationId);
        Assert.Contains("<Unknown><Value>retained</Value></Unknown>", document.OriginalXml, StringComparison.Ordinal);
        Assert.True(stream.CanRead);
    }

    /// <summary>Only exact source ARGB tokens replace the legacy fallback; malformed styling preserves the diagram and raw source.</summary>
    /// <param name="pen">The original optional pen fragment.</param>
    /// <param name="expected">The independently specified ARGB value, or null for the unchanged fallback.</param>
    [Theory]
    [InlineData("<Pen><Color>#FF00FF00</Color></Pen>", 0xFF00FF00u)]
    [InlineData("<Pen><Color>#80402010</Color></Pen>", 0x80402010u)]
    [InlineData("<Pen><Color>#00402010</Color></Pen>", 0x00402010u)]
    [InlineData("<Pen><Color>#ff1234ab</Color></Pen>", 0xFF1234ABu)]
    [InlineData("", null)]
    [InlineData("<Pen/>", null)]
    [InlineData("<Pen><Color/></Pen>", null)]
    [InlineData("<Pen><Color>#GG00FF00</Color></Pen>", null)]
    [InlineData("<Pen><Color>#123456</Color></Pen>", null)]
    [InlineData("<Pen><Color>FF00FF00</Color></Pen>", null)]
    [InlineData("<Pen><Color># FF00FF</Color></Pen>", null)]
    [InlineData("<Pen><Color>#FFFF00FF00</Color></Pen>", null)]
    public void AuthoredLinkColorPreservesExactArgbOrKeepsTheFallback(string pen, uint? expected)
    {
        var xml = Diagram.Replace("<Link Id=\"edge\">", "<Link Id=\"edge\">" + pen, StringComparison.Ordinal);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "colors.xml", TestContext.Current.CancellationToken);
        var link = Assert.Single(document.Links);
        Assert.Equal(expected, link.StrokeColorArgb);
        Assert.Equal("a", link.OriginId);
        Assert.Equal("absent", link.DestinationId);
        Assert.Equal(new[] { "1, 2", "5, 6" }, link.Points);
        Assert.Single(document.Nodes);
        var retained = System.Xml.Linq.XDocument.Parse(document.OriginalXml).Descendants("Link").Single().Element("Pen");
        if (pen.Length == 0) { Assert.Null(retained); }
        else { Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XElement.Parse(pen), retained)); }
        Assert.True(stream.CanRead);
    }

    /// <summary>The original positional constructor remains usable and cannot invent a source stroke color.</summary>
    [Fact]
    public void ExistingLinkConstructorKeepsTheAbsentColorFallback()
    {
        var link = new DialogueViewLink("edge", "a", "b", "label", new[] { "1, 2" });
        Assert.Null(link.StrokeColorArgb);
        Assert.Null(link.ZIndex);
        Assert.Equal("label", link.Text);
        Assert.Equal(new[] { "1, 2" }, link.Points);
    }

    /// <summary>A shape's own pen preserves exact channel bits without requiring a fill or changing the source.</summary>
    /// <param name="pen">The original optional pen fragment.</param>
    /// <param name="expected">The independently specified ARGB value, or null for the unchanged fallback.</param>
    [Theory]
    [InlineData("<Pen><Color>#FF646464</Color></Pen>", 0xFF646464u)]
    [InlineData("<Pen><Color>#80402010</Color></Pen>", 0x80402010u)]
    [InlineData("<Pen><Color>#00402010</Color></Pen>", 0x00402010u)]
    [InlineData("<Pen><Color>#ff1234ab</Color></Pen>", 0xFF1234ABu)]
    [InlineData("", null)]
    [InlineData("<Pen/>", null)]
    [InlineData("<Pen><Color/></Pen>", null)]
    [InlineData("<Pen><Color>#GG00FF00</Color></Pen>", null)]
    [InlineData("<Pen><Color>#123456</Color></Pen>", null)]
    [InlineData("<Pen><Color>FF646464</Color></Pen>", null)]
    [InlineData("<Pen><Color># FF6464</Color></Pen>", null)]
    [InlineData("<Pen><Color>#FFFF646464</Color></Pen>", null)]
    public void AuthoredShapeOutlinePreservesExactArgbOrKeepsTheFallback(string pen, uint? expected)
    {
        var xml = $"""
            <Diagram Version="12"><Nodes><Node Id="shape" Class="std:ShapeNode"><Text>Original label</Text>
            <Bounds>1,2,30,40</Bounds><ToolTip>0x01031459</ToolTip>{pen}</Node></Nodes></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "outline.xml", TestContext.Current.CancellationToken);
        var node = Assert.Single(document.Nodes);
        Assert.Equal(expected, node.ShapeStrokeColorArgb);
        Assert.Null(node.ShapeFillColorArgb);
        Assert.Equal("Original label", node.Text);
        Assert.Equal(new DialogueViewBounds(1, 2, 30, 40), node.Bounds);
        Assert.Equal(new uint[] { 0x01031459 }, node.FormIds);
        Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(xml),
            System.Xml.Linq.XDocument.Parse(document.OriginalXml)));
        Assert.True(stream.CanRead);
    }

    /// <summary>A shape's own text color preserves literal channels or leaves the inherited foreground unchanged.</summary>
    /// <param name="color">The optional source token; null omits the entire property.</param>
    /// <param name="expected">The independently specified ARGB value, or null for the unchanged fallback.</param>
    [Theory]
    [InlineData("#FF000000", 0xFF000000u)]
    [InlineData("#80402010", 0x80402010u)]
    [InlineData("#00402010", 0x00402010u)]
    [InlineData("#ff1234ab", 0xFF1234ABu)]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("#GG00FF00", null)]
    [InlineData("#123456", null)]
    [InlineData("FF000000", null)]
    public void AuthoredShapeTextColorPreservesExactArgbOrKeepsTheFallback(string? color, uint? expected)
    {
        var fragment = color is null ? string.Empty : $"<TextColor>{color}</TextColor>";
        var xml = $"""
            <Diagram><Nodes><Node Id="shape" Class="std:ShapeNode"><Text>Original label</Text>{fragment}</Node></Nodes></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "text-color.xml", TestContext.Current.CancellationToken);
        var node = Assert.Single(document.Nodes);
        Assert.Equal(expected, node.ShapeTextColorArgb);
        Assert.Null(node.ShapeStrokeColorArgb);
        Assert.Null(node.ShapeFillColorArgb);
        Assert.Equal("Original label", node.Text);
        Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(xml),
            System.Xml.Linq.XDocument.Parse(document.OriginalXml)));
        Assert.True(stream.CanRead);
    }

    /// <summary>A table or unknown node cannot acquire shape styling from plausible explicit colors.</summary>
    /// <param name="kind">The unsupported original node class.</param>
    [Theory]
    [InlineData("std:TableNode")]
    [InlineData("custom:Shape")]
    [InlineData("std:shapenode")]
    public void OtherNodeClassesKeepTheShapeColorFallback(string kind)
    {
        var xml = $"""
            <Diagram><Nodes><Node Id="other" Class="{kind}"><Text>Retained</Text>
            <Pen><Color>#FF646464</Color></Pen><TextColor>#FF000000</TextColor></Node></Nodes></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "other-node.xml", TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(document.Nodes).ShapeStrokeColorArgb);
        Assert.Null(document.Nodes[0].ShapeTextColorArgb);
        Assert.Contains("#FF646464", document.OriginalXml, StringComparison.Ordinal);
    }

    /// <summary>Nested, global and sibling colors cannot supply absent styling, and a later read cannot mutate the first.</summary>
    [Fact]
    public void ShapeColorsStayLocalToTheirNodeAndDocument()
    {
        const string xml = """
            <Diagram><Nodes>
            <Node Id="a" Class="std:ShapeNode"><Pen><Color>#FF646464</Color></Pen><TextColor>#FF000000</TextColor></Node>
            <Node Id="b" Class="std:ShapeNode"><Unknown><Pen><Color>#FF1234AB</Color></Pen><TextColor>#FF1234AB</TextColor></Unknown></Node>
            </Nodes><Properties><ShapePen><Color>#FF00FF00</Color></ShapePen><TextColor>#FF00FF00</TextColor></Properties></Diagram>
            """;
        using var originalStream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var original = DialogueViewReader.Read(originalStream, "same.xml", TestContext.Current.CancellationToken);
        using var replacementStream = new MemoryStream(Encoding.UTF8.GetBytes(xml
            .Replace("#FF646464", "#80402010", StringComparison.Ordinal).Replace("#FF000000", "#00402010", StringComparison.Ordinal)));
        var replacement = DialogueViewReader.Read(replacementStream, "same.xml", TestContext.Current.CancellationToken);
        Assert.Equal(0xFF646464u, original.Nodes[0].ShapeStrokeColorArgb);
        Assert.Equal(0x80402010u, replacement.Nodes[0].ShapeStrokeColorArgb);
        Assert.Null(original.Nodes[1].ShapeStrokeColorArgb);
        Assert.Null(replacement.Nodes[1].ShapeStrokeColorArgb);
        Assert.Equal(0xFF000000u, original.Nodes[0].ShapeTextColorArgb);
        Assert.Equal(0x00402010u, replacement.Nodes[0].ShapeTextColorArgb);
        Assert.Null(original.Nodes[1].ShapeTextColorArgb);
        Assert.Null(replacement.Nodes[1].ShapeTextColorArgb);
        Assert.Contains("#FF646464", original.OriginalXml, StringComparison.Ordinal);
        Assert.Contains("#FF000000", original.OriginalXml, StringComparison.Ordinal);
        Assert.True(originalStream.CanRead);
        Assert.True(replacementStream.CanRead);
    }

    /// <summary>Explicit shape fills retain independent channel values, including zero alpha, without changing source XML.</summary>
    /// <param name="color">The referenced solid brush's literal color token.</param>
    /// <param name="expected">The independently specified ARGB channels, or the unchanged fallback.</param>
    [Theory]
    [InlineData("#FFF0CC60", 0xFFF0CC60u)]
    [InlineData("#80402010", 0x80402010u)]
    [InlineData("#00402010", 0x00402010u)]
    [InlineData("#ff1234ab", 0xFF1234ABu)]
    [InlineData("#GG00FF00", null)]
    [InlineData("#F0CC60", null)]
    [InlineData("", null)]
    public void ExplicitSolidShapeFillPreservesArgbAndOriginalXml(string color, uint? expected)
    {
        var xml = $"""
            <Diagram Version="12"><Nodes><Node Id="shape" Class="std:ShapeNode"><Text>Original label</Text>
            <Bounds>1,2,30,40</Bounds><Transparent>False</Transparent><Brush Id="paint"/></Node></Nodes>
            <Resources><Brushes><Brush Index="paint" Type="Solid"><Color>{color}</Color></Brush></Brushes></Resources></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "fill.xml", TestContext.Current.CancellationToken);
        var node = Assert.Single(document.Nodes);
        Assert.Equal(expected, node.ShapeFillColorArgb);
        Assert.Equal("Original label", node.Text);
        Assert.Equal(new DialogueViewBounds(1, 2, 30, 40), node.Bounds);
        Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(xml),
            System.Xml.Linq.XDocument.Parse(document.OriginalXml)));
        Assert.True(stream.CanRead);
    }

    /// <summary>Unknown classes, transparency and brush references cannot borrow a plausible fill from other source fields.</summary>
    /// <param name="kind">The original node class.</param><param name="transparency">The explicit transparency fragment.</param>
    /// <param name="reference">The node's optional brush reference.</param><param name="brushType">The resource's authored brush type.</param>
    [Theory]
    [InlineData("std:TableNode", "<Transparent>False</Transparent>", "<Brush Id='paint'/>", "Solid")]
    [InlineData("custom:Shape", "<Transparent>False</Transparent>", "<Brush Id='paint'/>", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>True</Transparent>", "<Brush Id='paint'/>", "Solid")]
    [InlineData("std:ShapeNode", "", "<Brush Id='paint'/>", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>false</Transparent>", "<Brush Id='paint'/>", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>False</Transparent>", "", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>False</Transparent>", "<Brush Id='missing'/>", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>False</Transparent>", "<Brush Id='Paint'/>", "Solid")]
    [InlineData("std:ShapeNode", "<Transparent>False</Transparent>", "<Brush Id='paint'/>", "Gradient")]
    public void UnsupportedShapeFillKeepsTheExistingFallback(string kind, string transparency, string reference, string brushType)
    {
        var xml = $"""
            <Diagram Version="12"><Nodes><Node Id="shape" Class="{kind}"><Text>Retained</Text>{transparency}{reference}</Node></Nodes>
            <Properties><ShapeBrush Id="paint"/></Properties>
            <Resources><Brushes><Brush Index="paint" Type="{brushType}"><Color>#FFF0CC60</Color></Brush></Brushes></Resources></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "unsupported-fill.xml", TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(document.Nodes).ShapeFillColorArgb);
        Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(xml),
            System.Xml.Linq.XDocument.Parse(document.OriginalXml)));
        Assert.True(stream.CanRead);
    }

    /// <summary>Each node and document resolves only its own explicit resource reference, retaining prior results after replacement.</summary>
    [Fact]
    public void ShapeFillReferencesStayLocalToTheirNodeAndDocument()
    {
        const string xml = """
            <Diagram Version="12"><Nodes>
            <Node Id="a" Class="std:ShapeNode"><Transparent>False</Transparent><Brush Id="paint"/></Node>
            <Node Id="b" Class="std:ShapeNode"><Transparent>False</Transparent><Brush Id="missing"/></Node>
            </Nodes><Properties><ShapeBrush Id="paint"/></Properties>
            <Resources><Brushes><Brush Index="paint" Type="Solid"><Color>#FFF0CC60</Color></Brush></Brushes></Resources></Diagram>
            """;
        using var originalStream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var original = DialogueViewReader.Read(originalStream, "same.xml", TestContext.Current.CancellationToken);
        using var replacementStream = new MemoryStream(Encoding.UTF8.GetBytes(xml.Replace("#FFF0CC60", "#FF1234AB", StringComparison.Ordinal)));
        var replacement = DialogueViewReader.Read(replacementStream, "same.xml", TestContext.Current.CancellationToken);
        Assert.Equal(0xFFF0CC60u, original.Nodes[0].ShapeFillColorArgb);
        Assert.Equal(0xFF1234ABu, replacement.Nodes[0].ShapeFillColorArgb);
        Assert.Null(original.Nodes[1].ShapeFillColorArgb);
        Assert.Null(replacement.Nodes[1].ShapeFillColorArgb);
        Assert.Contains("#FFF0CC60", original.OriginalXml, StringComparison.Ordinal);
        Assert.True(originalStream.CanRead);
        Assert.True(replacementStream.CanRead);
    }

    /// <summary>An unrelated indexed resource cannot impersonate a solid brush.</summary>
    [Fact]
    public void ShapeFillRejectsAnIndexedNonBrushResource()
    {
        const string xml = """
            <Diagram><Nodes><Node Id="shape" Class="std:ShapeNode"><Transparent>False</Transparent><Brush Id="paint"/></Node></Nodes>
            <Resources><Brushes><Unknown Index="paint" Type="Solid"><Color>#FFF0CC60</Color></Unknown></Brushes></Resources></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "wrong-resource.xml", TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(document.Nodes).ShapeFillColorArgb);
        Assert.Contains("<Unknown", document.OriginalXml, StringComparison.Ordinal);
    }

    /// <summary>Nodes and links retain their own explicit stacking values; unsupported tokens keep the existing fallback.</summary>
    /// <param name="fragment">The optional authored index element.</param>
    /// <param name="expected">The independent expected integer or null.</param>
    [Theory]
    [InlineData("", null)]
    [InlineData("<ZIndex/>", null)]
    [InlineData("<ZIndex>9</ZIndex>", 9)]
    [InlineData("<ZIndex>-3</ZIndex>", -3)]
    [InlineData("<ZIndex>2147483647</ZIndex>", int.MaxValue)]
    [InlineData("<ZIndex>-2147483648</ZIndex>", int.MinValue)]
    [InlineData("<ZIndex>2147483648</ZIndex>", null)]
    [InlineData("<ZIndex>1,000</ZIndex>", null)]
    [InlineData("<ZIndex>1.5</ZIndex>", null)]
    public void AuthoredStackingPreservesIntegerIndicesOrFallback(string fragment, int? expected)
    {
        var xml = $"""
            <Diagram><Nodes><Node Id="not-an-index">{fragment}</Node><Node Id="unindexed"/></Nodes>
            <Links><Link Id="edge">{fragment}</Link><Link Id="unindexed"/></Links><Properties><ZIndex>999</ZIndex></Properties></Diagram>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var document = DialogueViewReader.Read(stream, "stacking.xml", TestContext.Current.CancellationToken);
        Assert.Equal(expected, document.Nodes[0].ZIndex);
        Assert.Equal(expected, document.Links[0].ZIndex);
        Assert.Null(document.Nodes[1].ZIndex);
        Assert.Null(document.Links[1].ZIndex);
        Assert.True(System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(xml),
            System.Xml.Linq.XDocument.Parse(document.OriginalXml)));
        Assert.True(stream.CanRead);
    }

    /// <summary>The original positional constructor cannot invent authored shape styling.</summary>
    [Fact]
    public void ExistingNodeConstructorKeepsTheAbsentFillFallback()
    {
        var node = new DialogueViewNode("shape", "std:ShapeNode", "label", "", null, Array.Empty<uint>());
        Assert.Null(node.ShapeFillColorArgb);
        Assert.Null(node.ShapeStrokeColorArgb);
        Assert.Null(node.ShapeTextColorArgb);
        Assert.Null(node.ZIndex);
        Assert.Equal("label", node.Text);
    }

    /// <summary>Rejects invalid structure and dangerous XML declarations.</summary>
    [Theory]
    [InlineData("<root/>")]
    [InlineData("<Diagram><Nodes><Node Id='x'/><Node Id='x'/></Nodes></Diagram>")]
    [InlineData("<Diagram><Nodes><Node Id='x'><Bounds>NaN,0,1,2</Bounds></Node></Nodes></Diagram>")]
    [InlineData("<Diagram><Nodes><Node Id='x'><Bounds>0,0,-1,2</Bounds></Node></Nodes></Diagram>")]
    public void RejectsMalformedDiagrams(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        Assert.Throws<InvalidDataException>(() => DialogueViewReader.Read(stream, "invalid.xml"));
    }

    /// <summary>External entities are disabled even when a diagram otherwise has the correct root.</summary>
    [Fact]
    public void RejectsDtdDeclarations()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE Diagram [<!ENTITY x SYSTEM 'file:///private'>]><Diagram>&x;</Diagram>"));
        Assert.Throws<System.Xml.XmlException>(() => DialogueViewReader.Read(stream, "external.xml"));
    }

    /// <summary>Reads DialogueViews folders in Scripts.zip and ignores unrelated XML configuration.</summary>
    [Fact]
    public void ReadsSidecarsFromZipWithoutExtractingFiles()
    {
        var path = Path.Combine(Path.GetTempPath(), "dialogue-views-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(zip.CreateEntry("Data/DialogueViews/01000001.xml").Open())) { writer.Write(Diagram); }
                using var ignored = new StreamWriter(zip.CreateEntry("Data/Scripts/config.xml").Open());
                ignored.Write("<unrelated/>");
            }
            var document = Assert.Single(DialogueViewReader.ReadPath(path, TestContext.Current.CancellationToken));
            Assert.EndsWith("!/Data/DialogueViews/01000001.xml", document.Source, StringComparison.Ordinal);
        }
        finally { File.Delete(path); }
    }
}
