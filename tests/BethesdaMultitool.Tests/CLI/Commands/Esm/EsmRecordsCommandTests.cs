using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Esm;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Esm;

/// <summary>
///     <c>esm records</c>: the Records tree the app builds (EsmBrowserTreeBuilder, moved to Core for this command) and
///     a record's panel and buttons, on a synthetic FalloutNV.esm written by the test: the NPC "RecordsTestNpc"
///     (0x00010001), the message "RecordsTestMessage" (0x00010002) and the worldspace "RecordsTestWorld" whose
///     persistent cell places the NPC once (ACHR 0x00010020).
/// </summary>
public sealed class EsmRecordsCommandTests
{
    private const uint NpcId = 0x00010001;
    private const uint MessageId = 0x00010002;
    private const uint WorldId = 0x00010010;
    private const uint PersistentCellId = 0x00010011;
    private const uint PlacedNpcId = 0x00010020;

    /// <summary>
    ///     The tree holds the app's categories with their own icon (Characters: U+E77B), the NPC's row named by its
    ///     FULL with its FormID and editor ID, and the Placed References category from the file's own scan. Near
    ///     misses: the placements left out (no Placed References), a type node left unrealized (no record rows).
    /// </summary>
    [Fact]
    public async Task TheTreeHoldsTheAppsCategoriesTypesAndRows()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());

        using var loaded = await SemanticFileLoader.LoadAsync(plugin,
            cancellationToken: TestContext.Current.CancellationToken);
        var view = EsmRecordsCommand.RecordsView.Build(loaded, TestContext.Current.CancellationToken);

        var characters = Assert.Single(view.Tree, node => node.DisplayName == "Characters");
        Assert.Equal("", characters.IconGlyph);
        var npcs = Assert.Single(characters.Children, node => node.DisplayName == "NPCs");
        Assert.Equal(1, npcs.Count);
        var npc = Assert.Single(npcs.Children);
        Assert.Equal("Records Test Npc", npc.DisplayName);
        Assert.Equal("0x00010001", npc.FormIdHex);
        Assert.Equal("RecordsTestNpc", npc.EditorId);
        Assert.Equal("Record", npc.NodeType);

        var placed = Assert.Single(view.Tree, node => node.DisplayName == "Placed References");
        var achr = Assert.Single(placed.Children, node => node.DisplayName == "ACHR");
        Assert.Equal("0x00010020", Assert.Single(achr.Children).FormIdHex);
    }

    /// <summary>
    ///     The NPC's panel offers View NPC and View in World (its ACHR is in the placement index) but not View
    ///     Worldspace; the worldspace's offers View Worldspace only; the message offers none. The kind line names the
    ///     editor ID, which differs from the title. Near miss: View in World read from the record's own FormID text
    ///     without the placement index (true for the message too).
    /// </summary>
    [Fact]
    public async Task EachRecordsPanelStatesTheButtonsTheAppShows()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());
        using var loaded = await SemanticFileLoader.LoadAsync(plugin,
            cancellationToken: TestContext.Current.CancellationToken);
        var view = EsmRecordsCommand.RecordsView.Build(loaded, TestContext.Current.CancellationToken);

        var npc = EsmRecordsCommand.Panel(view, Assert.Single(Find(view, "RecordsTestNpc")).Node);
        Assert.Equal("Records Test Npc", npc.Title);
        Assert.Contains("RecordsTestNpc", npc.KindLine ?? "", StringComparison.Ordinal);
        Assert.True(npc.ViewNpc);
        Assert.True(npc.ViewInWorld);
        Assert.False(npc.ViewWorldspace);
        Assert.NotEmpty(npc.Sections);

        var world = EsmRecordsCommand.Panel(view,
            Assert.Single(Find(view, "RecordsTestWorld"),
                record => record.Node.FormIdHex == "0x00010010").Node);
        Assert.True(world.ViewWorldspace);
        Assert.False(world.ViewNpc);

        var message = EsmRecordsCommand.Panel(view,
            Assert.Single(Find(view, "RecordsTestMessage")).Node);
        Assert.False(message.ViewWorldspace);
        Assert.False(message.ViewInWorld);
        Assert.False(message.ViewNpc);
    }

    /// <summary>
    ///     A query is a 0x FormID, an editor ID (case ignored) or, when no editor ID matches, bare hex digits; a query
    ///     no row matches fails with the resource sentence. Near miss: an unmatched query printing an empty record.
    /// </summary>
    [Fact]
    public async Task RecordsAreFoundByFormIdOrEditorId()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());
        using var loaded = await SemanticFileLoader.LoadAsync(plugin,
            cancellationToken: TestContext.Current.CancellationToken);
        var view = EsmRecordsCommand.RecordsView.Build(loaded, TestContext.Current.CancellationToken);

        foreach (var query in new[] { "0x00010001", "recordstestnpc", "00010001" })
        {
            var match = Assert.Single(Find(view, query));
            Assert.Equal("0x00010001", match.Node.FormIdHex);
            Assert.Equal(query, match.Query);
            Assert.Equal("Characters", match.Category);
            Assert.Equal("NPCs", match.Type);
        }

        var error = Assert.Throws<InvalidOperationException>(() => Find(view, "NoSuchRecord"));
        Assert.Equal(CliText.Format("Cli_EsmRecords_RecordNotFound", "NoSuchRecord"), error.Message);
    }

    /// <summary>
    ///     Through the shipped executable (its trimmed JSON runtime): stdout is one JSON document holding the tree
    ///     (Characters with its icon key and code point, the NPC row) and the asked record's sections and buttons;
    ///     <c>--rows 0</c> leaves each type's rows out and counts them. Near miss: the found-install line or a log line
    ///     on stdout, which would make the document unparsable.
    /// </summary>
    [Fact]
    public async Task TheShippedExePrintsTheTreeAndARecordAsJson()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());
        var cancellationToken = TestContext.Current.CancellationToken;

        var run = await CliExeRunner.RunAsync(
            ["esm", "records", plugin, "--json", "--record", "RecordsTestNpc"], cancellationToken);

        Assert.True(run.ExitCode == 0, run.Describe());
        using var document = JsonDocument.Parse(run.StandardOutput);
        var root = document.RootElement;
        Assert.Equal("FalloutNewVegas", root.GetProperty("game").GetString());
        Assert.Equal("not read", root.GetProperty("saves").GetString());
        var characters = root.GetProperty("tree").EnumerateArray()
            .Single(node => node.GetProperty("label").GetString() == "Characters");
        Assert.Equal("Characters", characters.GetProperty("icon").GetProperty("key").GetString());
        Assert.Equal("U+E77B", characters.GetProperty("icon").GetProperty("glyph").GetString());
        var npcs = characters.GetProperty("children").EnumerateArray()
            .Single(node => node.GetProperty("label").GetString() == "NPCs");
        var row = Assert.Single(npcs.GetProperty("children").EnumerateArray());
        Assert.Equal("Record", row.GetProperty("type").GetString());
        Assert.Equal("0x00010001", row.GetProperty("formId").GetString());

        var record = Assert.Single(root.GetProperty("records").EnumerateArray());
        Assert.Equal("Records Test Npc", record.GetProperty("header").GetProperty("title").GetString());
        Assert.True(record.GetProperty("sections").GetArrayLength() > 0);
        var buttons = record.GetProperty("buttons");
        Assert.True(buttons.GetProperty("viewNpc").GetBoolean());
        Assert.True(buttons.GetProperty("viewInWorld").GetBoolean());
        Assert.False(buttons.GetProperty("viewWorldspace").GetBoolean());
        Assert.Equal(EsmRecordsCommand.NotComputed, buttons.GetProperty("viewLayout").GetString());

        var typesOnly = await CliExeRunner.RunAsync(["esm", "records", plugin, "--json", "--rows", "0"],
            cancellationToken);
        Assert.True(typesOnly.ExitCode == 0, typesOnly.Describe());
        using var types = JsonDocument.Parse(typesOnly.StandardOutput);
        var npcType = types.RootElement.GetProperty("tree").EnumerateArray()
            .Single(node => node.GetProperty("label").GetString() == "Characters")
            .GetProperty("children").EnumerateArray()
            .Single(node => node.GetProperty("label").GetString() == "NPCs");
        Assert.Equal(0, npcType.GetProperty("children").GetArrayLength());
        Assert.Equal(1, npcType.GetProperty("rowsOmitted").GetInt32());
    }

    /// <summary>
    ///     <c>-o</c> names a new file: an existing one is refused (exit 1, the resource sentence on stderr) and left as
    ///     it was. Near miss: the file overwritten.
    /// </summary>
    [Fact]
    public async Task AnExistingOutputFileIsRefusedAndKept()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = CliExeRunner.WriteFalloutNvEsm(directory, Fixture());
        var existing = Path.Combine(directory.Path, "records.json");
        await File.WriteAllTextAsync(existing, "keep", TestContext.Current.CancellationToken);

        var run = await CliExeRunner.RunAsync(["esm", "records", plugin, "--json", "-o", existing],
            TestContext.Current.CancellationToken);

        Assert.True(run.ExitCode == 1, run.Describe());
        Assert.Contains(CliText.Format("Cli_EsmRecords_OutputExists", existing), run.StandardError,
            StringComparison.Ordinal);
        Assert.Equal("keep", await File.ReadAllTextAsync(existing, TestContext.Current.CancellationToken));
    }

    private static EsmTestFileBuilder Fixture()
    {
        var builder = new EsmTestFileBuilder()
            .AddTopLevelGrup("NPC_",
                EsmTestFileBuilder.BuildRecord("NPC_", NpcId, 0,
                    ("EDID", Z("RecordsTestNpc")),
                    ("FULL", Z("Records Test Npc"))))
            .AddTopLevelGrup("MESG",
                EsmTestFileBuilder.BuildRecord("MESG", MessageId, 0,
                    ("EDID", Z("RecordsTestMessage")),
                    ("DESC", Z("A message.")),
                    ("FULL", Z("Records Test Message"))));
        builder.AddWorldspace(new EsmTestFileBuilder.WorldspaceData
        {
            FormId = WorldId,
            EditorId = "RecordsTestWorld",
            FullName = "Records Test World",
            PersistentCell = new EsmTestFileBuilder.CellData
            {
                FormId = PersistentCellId,
                EditorId = "RecordsTestWorldPersistent",
                PersistentRefs =
                [
                    new EsmTestFileBuilder.PlacedRefData
                    {
                        RecordType = "ACHR", FormId = PlacedNpcId, BaseFormId = NpcId, X = 100, Y = 100, Z = 0
                    }
                ]
            }
        });
        return builder;
    }

    private static IReadOnlyList<EsmRecordsCommand.SelectedRecord> Find(EsmRecordsCommand.RecordsView view,
        string query) => EsmRecordsCommand.Select(view, [query]);

    private static byte[] Z(string value) => Encoding.ASCII.GetBytes(value + "\0");
}
