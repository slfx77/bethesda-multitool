using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dialogue;

/// <summary>Checks an attributed original CK export and independent literal table geometry.</summary>
public sealed class DialogueViewTableTests
{
    private const string Simple = """
        <Diagram Version="12"><Nodes><Node Class="std:TableNode" Id="table">
        <Bounds>0,0,100,50</Bounds><Caption>Header</Caption><CaptionHeight>10</CaptionHeight>
        <Rows><Row><Height>15</Height></Row><Row><Height>25</Height></Row></Rows>
        <Columns><Column><Width>10</Width><ColumnStyle>0</ColumnStyle></Column><Column><Width>900</Width><ColumnStyle>0</ColumnStyle></Column></Columns>
        <Cells><Cell><Text>left</Text></Cell><Cell><Text>right</Text></Cell><Cell><Text>bottom-left</Text></Cell><Cell><Text>bottom-right</Text></Cell></Cells>
        </Node></Nodes></Diagram>
        """;

    /// <summary>The upstream LF-normalized identity and literal rectangles distinguish row order, spans and last-column fill.</summary>
    [Fact]
    public void OriginalCkExportRetainsTableTextStylesAndExactGeometry()
    {
        var bytes = OriginalBytes();
        Assert.Equal("d4243760a3a9e32f939d8a93626025bff2f91d35e5e5c4f09a2d4c3351da319c",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        using var stream = new MemoryStream(bytes);
        var document = DialogueViewReader.Read(stream, "0200AE2C.xml", TestContext.Current.CancellationToken);
        Assert.Equal(9, document.Nodes.Count);
        Assert.Equal(12, document.Links.Count);
        var backdrop = Assert.Single(document.Nodes, item => item.Id == "0");
        Assert.Equal("std:ShapeNode", backdrop.Kind);
        Assert.Equal(0xFFF0CC60u, backdrop.ShapeFillColorArgb);
        Assert.Equal(0xFF646464u, backdrop.ShapeStrokeColorArgb);
        Assert.Equal(0xFF000000u, backdrop.ShapeTextColorArgb);
        Assert.Equal(new DialogueViewBounds(-225, 95, 1578, 1174), backdrop.Bounds);
        Assert.Equal(new int?[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, document.Nodes.Select(item => item.ZIndex));
        Assert.Equal(new int?[] { 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 }, document.Links.Select(item => item.ZIndex));
        Assert.Equal(new[] { "9", "10", "11", "12", "13", "14" },
            document.Links.Where(link => link.StrokeColorArgb == 0xFF00FF00u).Select(link => link.Id));
        Assert.Equal(new[] { "15", "16", "17", "18", "19", "20" },
            document.Links.Where(link => link.StrokeColorArgb == 0xFF000000u).Select(link => link.Id));
        Assert.Equal(8, document.Nodes.Count(node => node.Table is not null));
        Assert.All(document.Nodes.Where(node => node.Table is not null), node =>
        {
            Assert.Null(node.ShapeStrokeColorArgb);
            Assert.Null(node.ShapeTextColorArgb);
        });
        var node = Assert.Single(document.Nodes, item => item.Id == "1");
        Assert.Equal(new DialogueViewBounds(-200, 520, 200, 196), node.Bounds);
        var table = Assert.IsType<DialogueViewTable>(node.Table);
        Assert.True(table.SupportsNativeLayout(node.Bounds!));
        Assert.Equal(60, table.CaptionHeight);
        Assert.Equal(new double[] { 44, 92 }, table.RowHeights);
        Assert.Equal(new double[] { 9, 689 }, table.Columns.Select(column => column.Width));
        Assert.Equal(4, table.Cells.Count);
        Assert.Equal(2, table.Cells[0].RowSpan);
        Assert.Equal("<b>I'll like to decorate my quarters.</b>", table.Cells[1].Text);
        Assert.Equal(0u, table.Cells[0].Style.Background);
        Assert.Equal(0xFFDCDCDCu, table.Cells[1].Style.Background);
        Assert.Equal(0xFFFFFFFFu, table.Cells[3].Style.Background);
        Assert.Equal(0xFFFFD780u, table.CaptionStyle.Background);
        Assert.Equal(0xFF000000u, table.CaptionStyle.Foreground);
        Assert.Equal(new DialogueViewFont("Arial", 9.75, false, false, false, "0"), table.Font);
        Assert.Contains("TextFormat.XValue=16", table.UninterpretedStyles);
        Assert.Contains("CellFrameStyle=2", table.UninterpretedStyles);
        Assert.Collection(table.PlaceCells(200),
            cell => { Assert.Equal(0, cell.Index); Assert.Equal(new DialogueViewBounds(0, 60, 9, 136), cell.Bounds); },
            cell => { Assert.Equal(1, cell.Index); Assert.Equal(new DialogueViewBounds(9, 60, 191, 44), cell.Bounds); },
            cell => { Assert.Equal(3, cell.Index); Assert.Equal(new DialogueViewBounds(9, 104, 191, 92), cell.Bounds); });
        var question = Assert.Single(DialogueViewStyledText.Read(table.Cells[1].Text, table.StyledText));
        Assert.True(question.Bold);
        Assert.Equal("I'll like to decorate my quarters.", question.Text);
        Assert.Contains("<ColumnStyle>0</ColumnStyle>", document.OriginalXml, StringComparison.Ordinal);
        Assert.True(stream.CanRead);
    }

    /// <summary>An explicit variant of the original global font reaches every table without losing unknown style evidence.</summary>
    [Fact]
    public void GlobalStrikeoutIsInheritedWithoutChangingOtherAuthoredStyles()
    {
        var xml = Encoding.UTF8.GetString(OriginalBytes());
        var original = Read(xml);
        var struck = Read(xml.Replace("<Strikeout>False</Strikeout>", "<Strikeout>True</Strikeout>", StringComparison.Ordinal));
        var originalTables = original.Nodes.Where(node => node.Table is not null).Select(node => node.Table!).ToArray();
        var struckTables = struck.Nodes.Where(node => node.Table is not null).Select(node => node.Table!).ToArray();
        Assert.Equal(8, struckTables.Length);
        for (var index = 0; index < struckTables.Length; index++)
        {
            Assert.False(originalTables[index].Font.Strikeout);
            Assert.Equal(originalTables[index].Font with { Strikeout = true }, struckTables[index].Font);
            Assert.Equal(originalTables[index].UninterpretedStyles, struckTables[index].UninterpretedStyles);
            Assert.Equal(originalTables[index].Cells, struckTables[index].Cells);
        }
        Assert.Contains("CellFrameStyle=2", struckTables[0].UninterpretedStyles);
        Assert.Contains("TextFormat.XValue=16", struckTables[0].UninterpretedStyles);
    }

    /// <summary>The authentic plain shape and empty links use safe inherited typography without changing table interpretation.</summary>
    [Fact]
    public void OriginalCkLabelsKeepPlainTextAndInheritedTypography()
    {
        using var source = new MemoryStream(OriginalBytes());
        var document = DialogueViewReader.Read(source, "0200AE2C.xml", TestContext.Current.CancellationToken);
        var shape = Assert.Single(document.Nodes, node => node.Kind == "std:ShapeNode");
        Assert.Equal(new DialogueViewLabelText("DSilHand_A03_AskDecoration *", "Arial", false, false, false, false, false), shape.LabelText);
        Assert.Equal(shape.Text, shape.LabelText!.Text);
        Assert.Equal(new DialogueViewTextRun("DSilHand_A03_AskDecoration *", false, false, false),
            Assert.Single(DialogueViewStyledText.Read(shape.LabelText.Text, shape.LabelText.StyledText)));
        Assert.Equal(12, document.Links.Count);
        Assert.All(document.Links, link => Assert.Equal(new DialogueViewLabelText("", "Arial", false, false, false, false, false), link.LabelText));
        Assert.All(document.Nodes.Where(node => node.Table is not null), node => Assert.Null(node.LabelText));
        var table = document.Nodes.Single(node => node.Id == "1").Table!;
        Assert.Equal(new DialogueViewFont("Arial", 9.75, false, false, false, "0"), table.Font);
        Assert.Equal(new DialogueViewBounds(9, 60, 191, 44), table.PlaceCells(200)[1].Bounds);
        Assert.Contains("CellFrameStyle=2", table.UninterpretedStyles);
    }

    /// <summary>A local font can clear inherited strikeout while preserving its independent underline flag and legacy constructor.</summary>
    [Fact]
    public void LocalFontCanClearGlobalStrikeoutAndKeepUnderline()
    {
        var xml = Simple.Replace("<Nodes>", """
            <Properties><Font><Name>Arial</Name><Size>12</Size><Unit>0</Unit><Strikeout>True</Strikeout></Font></Properties><Nodes>
            """, StringComparison.Ordinal);
        var inherited = Read(xml).Nodes[0].Table!;
        Assert.True(inherited.Font.Strikeout);
        Assert.False(inherited.Font.Underline);
        var local = Read(xml.Replace("<Caption>Header</Caption>", """
            <Caption>Header</Caption><Font><Name>Arial</Name><Size>12</Size><Unit>0</Unit><Underline>True</Underline><Strikeout>False</Strikeout></Font>
            """, StringComparison.Ordinal)).Nodes[0].Table!;
        Assert.Equal(new DialogueViewFont("Arial", 12, false, false, true, "0"), local.Font);
        Assert.False(local.Font.Strikeout);
        Assert.True(local.Font.Underline);
        Assert.Equal("left", local.Cells[0].Text);
        Assert.Empty(local.UninterpretedStyles);
    }

    /// <summary>The real sidecar follows the same folder/ZIP production routes without extraction or content flattening.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OriginalCkExportLoadsThroughFolderAndZip(bool archive)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dialogue-table-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = directory;
            if (archive)
            {
                path = Path.Combine(directory, "Scripts.zip");
                using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
                using var entry = zip.CreateEntry("Data/DialogueViews/0200AE2C.xml").Open();
                entry.Write(OriginalBytes());
            }
            else { File.WriteAllBytes(Path.Combine(directory, "0200AE2C.xml"), OriginalBytes()); }
            var document = Assert.Single(DialogueViewReader.ReadPath(path, TestContext.Current.CancellationToken));
            Assert.Equal(0xFFF0CC60u, document.Nodes.Single(node => node.Id == "0").ShapeFillColorArgb);
            Assert.Equal(0xFF646464u, document.Nodes.Single(node => node.Id == "0").ShapeStrokeColorArgb);
            Assert.Equal(0xFF000000u, document.Nodes.Single(node => node.Id == "0").ShapeTextColorArgb);
            Assert.Equal(0, document.Nodes.Single(node => node.Id == "0").ZIndex);
            Assert.Equal(20, document.Links.Single(link => link.Id == "20").ZIndex);
            var table = Assert.IsType<DialogueViewTable>(document.Nodes.Single(node => node.Id == "1").Table);
            Assert.Equal(60, table.CaptionHeight);
            Assert.Equal(689, table.Columns[1].Width);
            Assert.Equal(new DialogueViewBounds(9, 104, 191, 92), table.PlaceCells(200)[2].Bounds);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    /// <summary>Replacing the path cannot mutate a prior source's retained strings, table structure or raw XML.</summary>
    [Fact]
    public void PathReplacementDoesNotMutatePreviouslyReadTable()
    {
        var path = Path.Combine(Path.GetTempPath(), "dialogue-table-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllBytes(path, OriginalBytes());
            var first = Assert.Single(DialogueViewReader.ReadPath(path, TestContext.Current.CancellationToken));
            File.WriteAllText(path, Simple);
            var second = Assert.Single(DialogueViewReader.ReadPath(path, TestContext.Current.CancellationToken));
            Assert.Equal(9, first.Nodes.Count);
            Assert.Equal(0xFFF0CC60u, first.Nodes.Single(node => node.Id == "0").ShapeFillColorArgb);
            Assert.Equal(0xFF646464u, first.Nodes.Single(node => node.Id == "0").ShapeStrokeColorArgb);
            Assert.Equal(0xFF000000u, first.Nodes.Single(node => node.Id == "0").ShapeTextColorArgb);
            Assert.Equal(60, first.Nodes.Single(node => node.Id == "1").Table!.CaptionHeight);
            Assert.Contains("DSilHand_A03AD_Topic01", first.OriginalXml, StringComparison.Ordinal);
            var replacement = Assert.Single(second.Nodes);
            Assert.Equal("table", replacement.Id);
            Assert.Null(replacement.ShapeFillColorArgb);
            Assert.Null(replacement.ShapeStrokeColorArgb);
            Assert.Null(replacement.ShapeTextColorArgb);
            Assert.Null(replacement.ZIndex);
            Assert.Equal("Header", replacement.Table!.Caption);
            Assert.Equal(new DialogueViewBounds(10, 10, 90, 15), replacement.Table.PlaceCells(100)[1].Bounds);
        }
        finally { File.Delete(path); }
    }

    /// <summary>A two-axis merge covers its original empty ordinals without moving the remaining cells.</summary>
    [Fact]
    public void ColumnAndRowSpansPreserveOriginalOrdinals()
    {
        var xml = """
            <Diagram><Nodes><Node Id="x" Class="std:TableNode"><Bounds>0,0,100,30</Bounds><CaptionHeight>0</CaptionHeight>
            <Rows><Row><Height>10</Height></Row><Row><Height>20</Height></Row></Rows>
            <Columns><Column><Width>10</Width></Column><Column><Width>20</Width></Column><Column><Width>500</Width></Column></Columns>
            <Cells><Cell><Text>merged</Text><ColumnSpan>2</ColumnSpan><RowSpan>2</RowSpan></Cell><Cell/><Cell><Text>top</Text></Cell><Cell/><Cell/><Cell><Text>bottom</Text></Cell></Cells>
            </Node></Nodes></Diagram>
            """;
        var table = Read(xml).Nodes[0].Table!;
        Assert.Collection(table.PlaceCells(100),
            cell => { Assert.Equal(0, cell.Index); Assert.Equal(new DialogueViewBounds(0, 0, 30, 30), cell.Bounds); },
            cell => { Assert.Equal(2, cell.Index); Assert.Equal(new DialogueViewBounds(30, 0, 70, 10), cell.Bounds); },
            cell => { Assert.Equal(5, cell.Index); Assert.Equal(new DialogueViewBounds(30, 10, 70, 20), cell.Bounds); });
    }

    /// <summary>Invalid source geometry and content hidden under a span are rejected instead of normalized or lost.</summary>
    [Theory]
    [InlineData("<Height>15</Height>", "<Height>-1</Height>")]
    [InlineData("<Height>15</Height>", "<Height>NaN</Height>")]
    [InlineData("<CaptionHeight>10</CaptionHeight>", "<CaptionHeight>Infinity</CaptionHeight>")]
    [InlineData("<Width>10</Width>", "<Width>101</Width>")]
    [InlineData("<Text>left</Text>", "<Text>left</Text><RowSpan>0</RowSpan>")]
    [InlineData("<Text>left</Text>", "<Text>left</Text><RowSpan>3</RowSpan>")]
    [InlineData("<Text>left</Text>", "<Text>left</Text><ColumnSpan>2</ColumnSpan>")]
    [InlineData("<Text>left</Text>", "<Text>left</Text><RowSpan>2</RowSpan>")]
    public void MalformedTableGeometryIsRejected(string before, string after)
        => Assert.Throws<InvalidDataException>(() => Read(Simple.Replace(before, after, StringComparison.Ordinal)));

    /// <summary>Unknown styles remain source evidence while unsupported markup remains printable, inert text.</summary>
    [Fact]
    public void UnknownStylesAndMarkupAreRetainedWithoutExecution()
    {
        var table = Read(Simple.Replace("<ColumnStyle>0</ColumnStyle>", "<ColumnStyle>99</ColumnStyle>", StringComparison.Ordinal)).Nodes[0].Table!;
        Assert.Equal("99", table.Columns[0].Style);
        Assert.Contains("ColumnStyle=99", table.UninterpretedStyles);
        Assert.False(table.SupportsNativeLayout(new DialogueViewBounds(0, 0, 100, 50)));
        Assert.False(Read(Simple).Nodes[0].Table!.SupportsNativeLayout(new DialogueViewBounds(0, 0, 100, 49)));
        var unknownVersion = Read(Simple.Replace("Version=\"12\"", "Version=\"99\"", StringComparison.Ordinal)).Nodes[0].Table!;
        Assert.Contains("DiagramVersion=99", unknownVersion.UninterpretedStyles);
        Assert.False(unknownVersion.SupportsNativeLayout(new DialogueViewBounds(0, 0, 100, 50)));
        var run = Assert.Single(DialogueViewStyledText.Read("<color=#FF0000>source</color>", true));
        Assert.Equal("<color=#FF0000>source</color>", run.Text);
        Assert.False(run.Bold);
    }

    /// <summary>Literal whitespace and entities survive the small supported style subset.</summary>
    [Fact]
    public void BalancedStylesPreserveLiteralTextAndLineBreaks()
    {
        Assert.Collection(DialogueViewStyledText.Read("<b>head</b>\n<i>middle &amp; &lt;source&gt;</i><u>end</u>", true),
            run => Assert.Equal(new DialogueViewTextRun("head", true, false, false), run),
            run => Assert.Equal(new DialogueViewTextRun("\n", false, false, false), run),
            run => Assert.Equal(new DialogueViewTextRun("middle & <source>", false, true, false), run),
            run => Assert.Equal(new DialogueViewTextRun("end", false, false, true), run));
    }

    /// <summary>Only a balanced literal formatting subset is interpreted; disabled or malformed text stays intact.</summary>
    [Theory]
    [InlineData("<b><i>x</i></b>", false)]
    [InlineData("<b>x", true)]
    [InlineData("<b><i>x</b></i>", true)]
    [InlineData("<a href='file:///source'>x</a>", true)]
    public void DisabledOrUnsupportedStyledTextStaysLiteral(string text, bool enabled)
    {
        var run = Assert.Single(DialogueViewStyledText.Read(text, enabled));
        Assert.Equal(new DialogueViewTextRun(text, false, false, false), run);
    }

    /// <summary>Pre-cancellation preserves the borrowed source cursor and original cancellation identity.</summary>
    [Fact]
    public void CanceledReadDoesNotConsumeBorrowedSource()
    {
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(Simple));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => DialogueViewReader.Read(source, "canceled.xml", cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, source.Position);
        Assert.True(source.CanRead);
    }

    private static DialogueViewDocument Read(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return DialogueViewReader.Read(stream, "literal.xml", TestContext.Current.CancellationToken);
    }

    private static byte[] OriginalBytes()
    {
        // Git may use CRLF in a Windows checkout. Normalize line endings only; preserve the original XML content.
        var path = Path.Combine(SourceContract.RepoRoot, "tests", "BethesdaMultitool.Tests", "Resources", "DialogueViews", "0200AE2C.xml");
        return Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
