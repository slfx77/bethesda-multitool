using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

public sealed class DaggerfallQbn1995Tests
{
    // Independent of the production size table. October FALL.EXE 0x32D18 and November 0x32ACA.
    private static readonly int[] Sizes = [20, 94, 436, 16, 24, 16, 27, 18, 266, 8];

    private static byte[] FileWith(params (int Section, byte[] Record)[] records)
    {
        var file = new byte[56 + records.Sum(r => r.Record.Length)];
        var offset = 56;
        for (var section = 0; section < Sizes.Length; section++)
        {
            Word(file, 36 + section * 2, offset);
            var rows = records.Where(r => r.Section == section).ToArray();
            Word(file, 16 + section * 2, rows.Length);
            foreach (var row in rows)
            {
                row.Record.CopyTo(file, offset);
                offset += row.Record.Length;
            }
        }
        return file;
    }

    private static void Word(byte[] bytes, int offset, int value) =>
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset), checked((short)value));

    private static void Dword(byte[] bytes, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);

    [Fact]
    public void AllTenStridesFrameAndPreserveTheUnknownSections()
    {
        var records = Sizes.Select((size, index) => (index, new byte[size])).ToArray();
        Word(records[6].Item2, 0x15, -12);
        Word(records[7].Item2, 4, -1);
        Word(records[7].Item2, 6, 3);
        records[2].Item2[^1] = 179;
        var file = FileWith(records);
        var quest = DaggerfallQuestFile.Create("demo", null, file);
        var program = Assert.IsType<DaggerfallQbn1995Program>(quest.Program1995);
        Assert.Null(quest.ProgramError);
        Assert.Equal(56, program.Header.Length);
        Assert.Equal(94, Assert.Single(program.Section1).Length);
        Assert.Equal(179, Assert.Single(program.Section2).Span[^1]);
        Assert.Equal(-12, Assert.Single(program.Clocks).Kind2Argument);
        Assert.Equal(-1, Assert.Single(program.Foes).Section2Index);
        Assert.Equal(3, program.Foes[0].Count);
        Assert.Equal(266, Assert.Single(program.Actions).Raw.Length);
        Assert.Empty(program.TrailingBytes.ToArray());

        for (var section = 0; section < Sizes.Length; section++)
        {
            var truncated = file[..(program.Offsets[section] + Sizes[section] - 1)];
            Assert.False(DaggerfallQbnFile.TryParse1995(truncated, out _, out _));
        }
        var gap = (byte[])file.Clone();
        Word(gap, 38, 77);
        Assert.False(DaggerfallQbnFile.TryParse1995(gap, out _, out _));
        Word(gap, 38, 75);
        Assert.False(DaggerfallQbnFile.TryParse1995(gap, out _, out _));
        Word(file, 16, -1);
        Assert.NotNull(DaggerfallQuestFile.Create("bad", null, file).ProgramError);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void EachChangedStrideDisagreesWithTheNextPopulatedOffset(int delta)
    {
        for (var section = 0; section < Sizes.Length; section++)
        {
            var next = section == 1 ? 2 : 1;
            var nextOffset = 56 + Sizes[section] + delta;
            var qbn = new byte[nextOffset + Sizes[next]];
            Word(qbn, 36, 56);
            Word(qbn, 36 + 2 * section, 56);
            Word(qbn, 36 + 2 * next, nextOffset);
            Word(qbn, 16 + 2 * section, 1);
            Word(qbn, 16 + 2 * next, 1);
            Assert.False(DaggerfallQbnFile.TryParse1995(qbn, out _, out _));
        }
    }

    [Fact]
    public void RetailFilesWithAnEmptyItemSectionStillPayTheRetailSymbolBudget()
    {
        var symbol = DaggerfallQbnFixture.Symbol("state", 9, 0);
        var file = DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [DaggerfallQbnFixture.State(0, false, 1, 5921)]
        }, Enumerable.Repeat(symbol, DaggerfallQuestPreviewLimits.MaximumSymbols + 1).ToArray());
        Word(file, 36, 56);
        var quest = DaggerfallQuestFile.Create("RETAIL", null, file);
        Assert.NotNull(quest.Program);
        Assert.Null(quest.Program1995);
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallQuestPreviewLimits.Measure(file, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void FinalQrcRowSuppliesTheTopicAndOnlyCountedActionsExecute()
    {
        var topic = new byte[16];
        Dword(topic, 8, 0x10000 + 1000);
        var action = new byte[266];
        Word(action, 0, 53);
        Word(action, 4, 4);
        var qbn = FileWith((5, topic), (8, action));
        Array.Resize(ref qbn, qbn.Length + 532);
        byte[] qrc = [6, 0, 0xE8, 3, 8, 0, 0, 0, .. "This is some sample text"u8, 0xFF, 0xFE];
        var quest = DaggerfallQuestFile.Create("SAMPLE", qrc, qbn);
        var program = Assert.IsType<DaggerfallQbn1995Program>(quest.Program1995);
        Assert.Equal(532, program.TrailingBytes.Length);
        Assert.False(Assert.Single(program.Actions).HasDispatchCase);
        Assert.Equal(1000, Assert.Single(program.Topics).QrcTitleId);
        Assert.Equal("This is some sample text", Assert.Single(quest.Text!.Records).Text);
        Assert.Contains(quest.Diagnostics, d => d.Kind == DaggerfallQbnDiagnosticKind.OpcodeOutsideTable);
        Assert.Contains(quest.Diagnostics, d => d.Kind == DaggerfallQbnDiagnosticKind.TrailingBytes);
        Assert.DoesNotContain(quest.Diagnostics, d => d.Kind == DaggerfallQbnDiagnosticKind.MessageMissing);
        var admission = DaggerfallQuestPreviewLimits.Measure(qbn, qrc, TestContext.Current.CancellationToken);
        Assert.Equal(1, admission.Text.Rows);
        Assert.Equal(2, admission.Program.Records);
        var page = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(quest), new object(), 1);
        var catalog = ApplicationStrings.Create(CultureInfo.InvariantCulture);
        Assert.StartsWith("1995 demo quest program", page.Document.Caption!.Resolve(catalog), StringComparison.Ordinal);
        Assert.Contains("This is some sample text", page.Document.Text!.Resolve(catalog), StringComparison.Ordinal);
        var listing = DaggerfallQbnDumpWriter.Write(quest);
        Assert.Contains("53", listing, StringComparison.Ordinal);
        Assert.Contains("This is some sample text", listing, StringComparison.Ordinal);
        var textOnly = DaggerfallQuestFile.Create("SAMPLE", qrc, null);
        Assert.Equal(1000, Assert.Single(textOnly.MessageIds));
        Assert.Equal(1, DaggerfallQuestPreviewLimits.Measure(null, qrc,
            TestContext.Current.CancellationToken).Text.Rows);

        qrc[4] = 0xFF;
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallQuestPreviewLimits.Measure(qbn, qrc, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DecimalKeysResolveBySectionAndFullDwordInFileOrder()
    {
        var item = new byte[20];
        Dword(item, 12, 97295);
        var npc = new byte[16];
        Dword(npc, 8, 576);
        var qrc = DaggerfallTextFixture.TextRsc((1000,
            DaggerfallTextFixture.Bytes("%zin97295 %znn576 %zln576 %zin42949672960")));
        var qbn = FileWith((0, item), (0, item), (3, npc));
        var quest = DaggerfallQuestFile.Create("GIVEQ", qrc, qbn);
        var program = Assert.IsType<DaggerfallQbn1995Program>(quest.Program1995);
        Assert.Equal(0, program.FindMacroRecord(0, 97295));
        Assert.Null(program.FindMacroRecord(0, 97295 & 0xFFFF));
        Assert.Equal(0, program.FindMacroRecord(3, 576));
        Assert.Null(program.FindMacroRecord(4, 576));
        Assert.Equal(["%zin97295", "%znn576", "%zln576"], quest.Macros1995().Select(row => row.Macro.Token));
        Assert.Single(quest.Diagnostics, d => d.Kind == DaggerfallQbnDiagnosticKind.MacroUnresolved);
        var fields = DaggerfallRecordSource.BuildQuestRecord(quest).Fields;
        Assert.False(fields.ContainsKey("ProgramError"));
        Assert.Contains("M1000 item %zin97295 (key 97295) = section 0 record 0",
            Assert.IsType<string>(fields["References"]), StringComparison.Ordinal);
        Assert.Equal(3, DaggerfallQuestPreviewLimits.Measure(qbn, qrc,
            TestContext.Current.CancellationToken).Text.Macros);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(30)]
    [InlineData(31)]
    public void TimeWindowsWriteStateAndIgnoreAnswerAndCompletionBlocks(int opcode)
    {
        var bytes = new byte[266];
        Word(bytes, 0, opcode);
        Word(bytes, 4, 5);
        Dword(bytes, 0xE2 + 4, 102);
        Dword(bytes, 0xF6 + 4, 101);
        var action = DaggerfallQbn1995Action.Read(bytes);
        Assert.Equal("Window output state", action.Operands[0].Role);
        Assert.Equal(9, action.Operands[0].ReferenceSection);
        Assert.Empty(action.LiveMessages);
    }

    [Fact]
    public void Opcode11RemovesATopicAndFoeReadersUseTheFoeSection()
    {
        var bytes = new byte[266];
        Word(bytes, 4, 3);
        Word(bytes, 0, 11);
        var remove = DaggerfallQbn1995Action.Read(bytes);
        Assert.Equal("Remove registered dialog topic", remove.Name);
        Assert.Equal(5, remove.Operands[1].ReferenceSection);
        Word(bytes, 0, 9);
        Assert.Equal(7, DaggerfallQbn1995Action.Read(bytes).Operands[1].ReferenceSection);
        Word(bytes, 0, 22);
        var place = DaggerfallQbn1995Action.Read(bytes);
        Assert.Equal(7, place.Operands[1].ReferenceSection);
        Assert.Equal(4, place.Operands[2].ReferenceSection);
    }

    [Fact]
    public void RetailProgramAndRetailTextRetainTheirOwnLayout()
    {
        var qbn = DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [DaggerfallQbnFixture.State(0, false, 1, 5921)]
        });
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Retail")));
        var quest = DaggerfallQuestFile.Create("RETAIL", qrc, qbn);
        Assert.Null(quest.Program1995);
        Assert.Null(quest.ProgramError);
        Assert.Single(quest.Program!.States);
        Assert.Single(quest.Text!.Records);
        Assert.False(DaggerfallQbnFile.TryParse1995(qbn, out _, out _));
    }
}
