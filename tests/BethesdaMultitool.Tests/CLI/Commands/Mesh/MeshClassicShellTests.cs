using System.Globalization;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     The <c>mesh</c> commands' classic surface (cut-1c plan section 7, slice 8): <c>mesh formats</c> prints both XnGine
///     readers with their unit rows and every admission rule, and the help text names the classic <c>--game</c> values,
///     the classic data roots and the new archive kinds.
/// </summary>
public sealed class MeshClassicShellTests
{
    /// <summary>
    ///     Each classic reader's block of <c>mesh formats</c> carries its unit policy (for <c>bmt.xngine.3d</c> every row of
    ///     <see cref="ClassicModelUnits.Rows" />, for <c>bmt.redguard.3dc</c> the actor row) and every admission rule as
    ///     its id, condition and handling lines, in order. Control: the rows are scoped to those blocks, so the NIF
    ///     reader's block carries none of them.
    /// </summary>
    [Fact]
    public async Task Formats_PrintsBothXnGineReaders_WithTheirUnitRowsAndAdmissionRules()
    {
        var text = new StringWriter();

        var exit = await MeshDebugCommands.ExecuteFormatsAsync(false, text, new MemoryStream(), new StringWriter(),
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        var blocks = Blocks(text.ToString());
        var classic = new[]
        {
            (XnGineModelFormatMetadata.FormatId, XnGineModelFormatMetadata.Description),
            (Redguard3DcModelFormatMetadata.FormatId, Redguard3DcModelFormatMetadata.Description)
        };
        foreach (var (formatId, metadata) in classic)
        {
            var block = blocks[formatId];
            Assert.Contains("  unitPolicy: " + Plain(metadata.UnitPolicy), block);
            Assert.NotEmpty(metadata.AdmissionRules);
            var cursor = 0;
            foreach (var rule in metadata.AdmissionRules)
            {
                var at = block.IndexOf("  rule: " + Plain(rule.Id), cursor);
                Assert.True(at >= 0, $"{formatId}: rule {rule.Id} is missing or out of order");
                Assert.Equal("    condition: " + Plain(rule.Condition), block[at + 1]);
                Assert.Equal("    handling: " + Plain(rule.Handling), block[at + 2]);
                cursor = at + 3;
            }
        }

        var rows = ClassicModelUnits.DescribeRows();
        var actorRow = "Redguard actor row: " +
                       ClassicModelUnits.RedguardMetersPerUnit.ToString("R", CultureInfo.InvariantCulture) +
                       " m per native unit";
        Assert.Contains(blocks[XnGineModelFormatMetadata.FormatId], line => line.Contains(rows, StringComparison.Ordinal));
        Assert.Contains(blocks[Redguard3DcModelFormatMetadata.FormatId],
            line => line.Contains(actorRow, StringComparison.Ordinal));
        Assert.DoesNotContain(blocks["bmt.nif"], line => line.Contains(rows, StringComparison.Ordinal));
        Assert.DoesNotContain(blocks["bmt.nif"], line => line.Contains(actorRow, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The help text names the values the readers accept: every classic <c>--game</c> value the help lists is an XnGine
    ///     game, the data-root help names the classic install, and the inputs name the <c>.bs6</c> and <c>.rob</c>
    ///     archives. Controls: a NIF-era name is not an XnGine game and an XnGine name is not a NIF game, so each reader
    ///     refuses the other's values.
    /// </summary>
    [Fact]
    public void TheHelp_NamesTheClassicGamesDataRootsAndArchives()
    {
        var game = MeshCommand.CreateGameOption().Description!;
        var dataRoot = MeshCommand.CreateDataRootOption().Description!;

        foreach (var value in new[] { "daggerfall", "battlespire", "redguard" })
        {
            Assert.Contains(value, game, StringComparison.Ordinal);
            Assert.True(XnGineGameIdentity.TryParseXnGineGame(value, out _), value);
            Assert.Throws<ArgumentException>(() => NifModelUnits.ParseGame(value));
        }

        Assert.Contains("fnv", game, StringComparison.Ordinal);
        Assert.False(XnGineGameIdentity.TryParseXnGineGame("fnv", out _));
        Assert.Contains("classic install", dataRoot, StringComparison.Ordinal);
        Assert.Contains(".bs6", MeshCommand.SingleInputDescription, StringComparison.Ordinal);
        Assert.Contains(".rob", MeshCommand.SingleInputDescription, StringComparison.Ordinal);
        Assert.Equal(".bsa, .ba2, an XnGine .bs6, a Redguard .rob or a Brotherhood of Steel .clp",
            BethesdaModelWorkflow.ArchiveKinds);
    }

    /// <summary>The text output split into one list of lines per reader or writer, keyed by its format id.</summary>
    private static Dictionary<string, List<string>> Blocks(string output)
    {
        var blocks = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("reader: ", StringComparison.Ordinal) ||
                line.StartsWith("writer: ", StringComparison.Ordinal))
            {
                current = [];
                blocks[line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..]] = current;
            }

            current?.Add(line);
        }

        return blocks;
    }

    /// <summary>
    ///     The text as the formatter prints it, asserting it needs no escape (no backslash, line break, tab, control or
    ///     format character), so a line can be compared with the metadata verbatim.
    /// </summary>
    private static string Plain(string text)
    {
        Assert.DoesNotContain(text, static c => c is '\\' or '\r' or '\n' or '\t' || char.IsControl(c) ||
                                                char.GetUnicodeCategory(c) is UnicodeCategory.Format
                                                    or UnicodeCategory.LineSeparator
                                                    or UnicodeCategory.ParagraphSeparator);
        return text;
    }
}
