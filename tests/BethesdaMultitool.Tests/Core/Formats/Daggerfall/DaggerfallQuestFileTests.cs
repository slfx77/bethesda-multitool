using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Quest pairing: the QRC reads as a TEXT.RSC; the QBN decodes as a quest program and its bytes stay available raw.
/// </summary>
public class DaggerfallQuestFileTests
{
    [Fact]
    public void Create_ParsesTheTextHalf_AndKeepsTheCompiledHalfRaw()
    {
        var qrc = DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("You must find the vampire.")),
            (1001, [.. "Return to me."u8, 0xFF, .. "Come back."u8]));
        byte[] qbn = [0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0x3C, 0x00, .. new byte[240]];

        var quest = DaggerfallQuestFile.Create("s0000002", qrc, qbn);

        Assert.Equal("S0000002", quest.Name);
        Assert.NotNull(quest.Text);
        Assert.Equal([1000, 1001], quest.MessageIds);
        Assert.Equal("You must find the vampire.", quest.Text.FindById(1000)!.Text);
        Assert.Equal(["Return to me.", "Come back."], quest.Text.FindById(1001)!.Subrecords);

        Assert.Equal(qbn.Length, quest.Compiled.Length);
        Assert.Equal(DaggerfallQuestFile.QbnHeaderWords, quest.CompiledHeader.Count);
        Assert.Equal(2, quest.CompiledHeader[4]);
        Assert.Equal(0x003C, quest.CompiledHeader[6]);
        Assert.Equal(0, quest.CompiledHeader[0]);
    }

    [Fact]
    public void Create_ToleratesAMissingHalf()
    {
        var textOnly = DaggerfallQuestFile.Create("A",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("x"))), null);
        Assert.Single(textOnly.MessageIds);
        Assert.Equal(0, textOnly.Compiled.Length);
        Assert.All(textOnly.CompiledHeader, word => Assert.Equal(0, word));

        var compiledOnly = DaggerfallQuestFile.Create("B", null, [1, 0, 2, 0]);
        Assert.Null(compiledOnly.Text);
        Assert.Empty(compiledOnly.MessageIds);
        Assert.Equal(4, compiledOnly.Compiled.Length);
        Assert.Equal([1, 2], compiledOnly.CompiledHeader.Take(2));
    }

    [Fact]
    public void EnumerateNames_PairsTheHalvesByBaseName_AndIgnoresOtherFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-quests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("hello")));
            File.WriteAllBytes(Path.Combine(directory, "S0000002.QRC"), qrc);
            File.WriteAllBytes(Path.Combine(directory, "S0000002.QBN"), new byte[64]);
            File.WriteAllBytes(Path.Combine(directory, "$CUREVAM.qbn"), new byte[64]);
            File.WriteAllBytes(Path.Combine(directory, "TEXT.RSC"), qrc);

            Assert.Equal(["$CUREVAM", "S0000002"], DaggerfallQuestFile.EnumerateNames(directory));

            var paired = DaggerfallQuestFile.Load(directory, "S0000002");
            Assert.Single(paired.MessageIds);
            Assert.Equal(64, paired.Compiled.Length);

            var compiledOnly = DaggerfallQuestFile.Load(directory, "$CUREVAM");
            Assert.Null(compiledOnly.Text);
            Assert.Equal(64, compiledOnly.Compiled.Length);
        }
        finally
        {
            Directory.Delete(directory, true);
        }

        Assert.Empty(DaggerfallQuestFile.EnumerateNames(Path.Combine(directory, "gone")));
    }

    [Fact]
    public void Create_DecodesTheProgram_AndChecksItsMessagesAndMacrosAgainstTheText()
    {
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Find _magicitem_ before _ghost_ does.")));
        var qbn = Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, Hash("magicitem"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
                [ActionRecord(51, 1, 1000, Reference(9, 0)), ActionRecord(51, 1, 1001, Reference(9, 0))]
        });

        var quest = DaggerfallQuestFile.Create("S0000099", qrc, qbn);

        Assert.NotNull(quest.Program);
        Assert.Null(quest.ProgramError);
        Assert.Equal(2, quest.Program.Actions.Count);
        Assert.Equal(qbn.Length, quest.Compiled.Length);
        Assert.Equal([(1000, "magicitem"), (1000, "ghost")], quest.Macros().Select(m => (m.MessageId, m.Macro.Name)));

        // Message 1000 exists and _magicitem_ names the item, so only 1001 and _ghost_ are reported.
        Assert.Equal([DaggerfallQbnDiagnosticKind.MessageMissing, DaggerfallQbnDiagnosticKind.MacroUnresolved],
            quest.Diagnostics.Select(d => d.Kind));
        Assert.Contains("message 1001 (Action of record 1)", quest.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.Contains("macro 'ghost' (_x_", quest.Diagnostics[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_KeepsAQbnThatDoesNotTileRaw_AndSaysWhy()
    {
        byte[] qbn = [0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0x3C, 0x00, .. new byte[240]];

        var quest = DaggerfallQuestFile.Create("s0000002", null, qbn);

        Assert.Null(quest.Program);
        Assert.Equal(254, quest.Compiled.Length);
        Assert.Equal(2, quest.CompiledHeader[4]);
        Assert.Equal(
            "S0000002.QBN: 194 byte(s) follow the last section, which ends at 60, and there is no symbol table",
            quest.ProgramError);
        Assert.Equal([DaggerfallQbnDiagnosticKind.ProgramUnreadable, DaggerfallQbnDiagnosticKind.TextMissing],
            quest.Diagnostics.Select(d => d.Kind));
    }

    [Fact]
    public void Analyze_OffersATextOnlyQuestAsAProbableSibling_OnlyWhenEveryMacroResolves()
    {
        var program = Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 9, 5, Hash("letter"))],
            [DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castle"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        });
        var unrelated = Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        });
        DaggerfallQuestFile[] quests =
        [
            DaggerfallQuestFile.Create("P0B1XL08", null, program),
            DaggerfallQuestFile.Create("P0B10L08",
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Take _letter_ to _castle_."))), null),
            DaggerfallQuestFile.Create("M0B40Y04",
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Take _letter_ to _nowhere_."))), null),
            DaggerfallQuestFile.Create("A0C00Y04", null, unrelated),
            DaggerfallQuestFile.Create("S0000001",
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("x"))), unrelated)
        ];

        var notes = DaggerfallQuestPairing.Analyze(quests);

        // M0B40Y04 resolves one macro of two here and is passed over; the paired quest gets no note.
        Assert.Equal(
            [
                new DaggerfallQuestPairingNote("P0B1XL08", "P0B10L08", 2, 2),
                new DaggerfallQuestPairingNote("A0C00Y04", null, 0, 0)
            ],
            notes);
        Assert.Contains(DaggerfallQbnDiagnosticKind.TextMissing, quests[0].Diagnostics.Select(d => d.Kind));
        Assert.DoesNotContain(DaggerfallQbnDiagnosticKind.TextMissing, quests[4].Diagnostics.Select(d => d.Kind));
    }
}