using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The readable listing: names from the symbol table first, then from QRC macros by hash, then synthetic labels;
///     residue slots in braces; messages quoted from the QRC.
/// </summary>
public class DaggerfallQbnDumpWriterTests
{
    private static byte[] Qrc()
    {
        return DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Hello there.")),
            (1001, DaggerfallTextFixture.Bytes("Go to _castfort_ and find _prize_.")));
    }

    private static byte[] Qbn()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, Hash("prize")), Item(1, 0x02, -1, -1, Hash("other"))],
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("nobody"))],
            [DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castfort"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0")), State(1, true, 7, Hash("s1"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(29, 4, -1, Absent(9), Reference(9, 0), Reference(9, 1), Immediate(1000)),
                ActionRecord(51, 1, 1000, Reference(9, 0)),
                ActionRecord(7, 2, -1, Reference(9, 0), Reference(9, 1), Reference(9, 0), Absent(9, -2), Immediate(5)),
                ActionRecord(28, 2, -1, Reference(9, 1), Reference(3, 0))
            ]
        };
        return Build(sections, [Symbol("gold", 0, 0)]);
    }

    private static string[] Lines(string listing)
    {
        return listing.TrimEnd('\n').Split('\n');
    }

    [Fact]
    public void Write_NamesFromTheSymbolTable_ThenQrcMacros_ThenSynthetic()
    {
        var quest = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn());
        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest));

        Assert.StartsWith("QBN TEST0001: ", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("560 bytes, header flags 0x01, symbol table at 506 (1 entries)", lines[0], StringComparison.Ordinal);
        Assert.Equal("operand counts: baked 1.07 table (1.07, 88 opcodes)", lines[1]);
        Assert.Equal("text: TEST0001.QRC, 2 message(s)", lines[2]);
        Assert.Contains("names: 1 from the symbol table, 1 from QRC macros, 4 synthetic", lines);

        // Item 0 is "prize" to the QRC but "gold" to the symbol table, which wins; the place takes its macro name.
        Assert.Contains(lines, l => l.StartsWith("  I0:gold ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("prize", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  L0:castfort ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  P0 ", StringComparison.Ordinal) && l.Contains("group 21, remote", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  I1 ", StringComparison.Ordinal) && l.Contains("gold by level", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  S1 ", StringComparison.Ordinal) && l.Contains("global 7", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  gold ", StringComparison.Ordinal) && l.EndsWith("-> I0:gold", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_Actions_ShowOwnersOperandsMessagesAndResidue()
    {
        var quest = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn());
        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest));

        var prompt = Assert.Single(lines, l => l.StartsWith("  #0 ", StringComparison.Ordinal));
        Assert.Contains("op 29 prompt", prompt, StringComparison.Ordinal);
        Assert.Contains("owner - ", prompt, StringComparison.Ordinal);
        Assert.EndsWith(" S0 S1 1000", prompt, StringComparison.Ordinal);

        var say = Assert.Single(lines, l => l.StartsWith("  #1 ", StringComparison.Ordinal));
        Assert.EndsWith("  message 1000 \"Hello there.\"", say, StringComparison.Ordinal);

        // Op 7 stores two operands where COUNT.DAT gives five: the three the game also resolves are in braces.
        var clear = Assert.Single(lines, l => l.StartsWith("  #2 ", StringComparison.Ordinal));
        Assert.EndsWith(" S1 {S0} {~} {5}  [file count 2, table 5]", clear, StringComparison.Ordinal);

        var clicked = Assert.Single(lines, l => l.StartsWith("  #3 ", StringComparison.Ordinal));
        Assert.Contains("op 28 clicked npc [event]", clicked, StringComparison.Ordinal);
        Assert.EndsWith(" P0", clicked, StringComparison.Ordinal);

        Assert.Contains("diagnostics (1):", lines);
        Assert.Contains(lines, l => l.StartsWith("  OperandCountDiffers: #2 (op 7)", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_ACompiledOnlyQuest_SaysTheGameFindsNoText_AndCarriesTheSiblingNote()
    {
        var quest = DaggerfallQuestFile.Create("P0B1XL08", null, Qbn());
        var note = new DaggerfallQuestPairingNote("P0B1XL08", "P0B10L08", 2, 2);

        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest, note));

        Assert.Contains("text: none (the game looks for P0B1XL08.QRC and finds none)", lines);
        Assert.Contains(
            "probable text: P0B10L08.QRC (2 of 2 macros name records here; the game never attaches it)", lines);
        Assert.Contains(lines, l => l.StartsWith("  TextMissing: no P0B1XL08.QRC", StringComparison.Ordinal));
        // Without the QRC there are no macro names: the place keeps its synthetic label.
        Assert.Contains(lines, l => l.StartsWith("  L0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_AnUndecodableQbn_SaysWhy_AndSummarizeCountsRecords()
    {
        var bad = DaggerfallQuestFile.Create("bad", null, new byte[64]);
        Assert.Equal(
            "QBN BAD: 64 bytes, not decoded: BAD.QBN: 4 byte(s) follow the last section, which ends at 60, and there is no symbol table\n",
            DaggerfallQbnDumpWriter.Write(bad));
        Assert.Equal("QBN NONE: none\n", DaggerfallQbnDumpWriter.Write(DaggerfallQuestFile.Create("none", Qrc(), null)));

        var program = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn()).Program;
        Assert.NotNull(program);
        Assert.Equal("2 items, 1 NPC, 1 place, 0 clocks, 0 foes, 2 states, 4 actions",
            DaggerfallQbnDumpWriter.Summarize(program));
    }
}
