using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The QBN container and records against synthetic files in the verified retail layout
///     (<c>TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md</c>, section 8). Each test carries the near miss that a
///     plausible wrong reader would get right or wrong in the other direction.
/// </summary>
public class DaggerfallQbnFileTests
{
    /// <summary>
    ///     Two items, an NPC, a place, a clock, a foe, two states and two actions. In the writer's layout: items at 60,
    ///     place 98, NPC 122, sections 1 and 5 at 142, clock 142, states 175, foe 191, actions 205; 379 bytes.
    /// </summary>
    private static Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>> Sample()
    {
        return new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] =
                [Item(0, 0x00, 9, 5, Hash("letter"), 0, 1010), Item(1, 0x02, 100, 50, Hash("gold"))],
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, -8, 393, Hash("qgiver"), 1050)],
            [DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castfort"))],
            [DaggerfallQbnSection.Clock] = [Clock(0, 0x0011, 2, Hash("timer"))],
            [DaggerfallQbnSection.Foe] = [Foe(0, 145, 1, Hash("guard"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("timer")), State(1, false, 0, Hash("started"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(12, 2, -1, Reference(9, 1), Reference(6, 0)),
                ActionRecord(51, 1, 1001, Reference(9, 0))
            ]
        };
    }

    private static DaggerfallQbnFile ParseOk(byte[] bytes, DaggerfallQbnOpcodes? opcodes = null)
    {
        Assert.True(DaggerfallQbnFile.TryParse(bytes, "TEST.QBN", opcodes ?? DaggerfallQbnOpcodes.ForBuild(),
            out var file, out var error), error);
        return file;
    }

    private static string Refused(byte[] bytes)
    {
        Assert.False(DaggerfallQbnFile.TryParse(bytes, "TEST.QBN", out var file, out var error));
        Assert.Null(file);
        return error;
    }

    private static List<DaggerfallQbnDiagnosticKind> Kinds(DaggerfallQbnFile file)
    {
        return [.. file.Diagnostics.Select(d => d.Kind)];
    }

    [Fact]
    public void Parse_TilesTheWriterLayout_AndReadsEverySection()
    {
        var file = ParseOk(Build(Sample()));

        Assert.Equal(379, file.Bytes.Length);
        Assert.Equal([2, 0, 0, 1, 1, 0, 1, 1, 2, 2], file.Counts);
        Assert.Equal([60, 142, 0, 122, 98, 142, 142, 191, 205, 175], file.Offsets);
        Assert.Equal(0u, file.SymbolTableOffset);
        Assert.Empty(file.Diagnostics);

        Assert.True(file.Items[0].IsLetter);
        Assert.Equal(1010, file.Items[0].Message2);
        Assert.True(file.Items[1].IsGold);
        Assert.False(file.Items[1].IsLevelGold);
        Assert.Equal(100, file.Items[1].Word3);
        Assert.Equal(50, file.Items[1].Word5);
        Assert.Equal(DaggerfallQbnNpcKind.Individual, file.Npcs[0].KindClass);
        Assert.Equal(393, file.Npcs[0].Value);
        Assert.Equal(DaggerfallQbnPlaceScope.Remote, file.Places[0].Scope);
        Assert.Equal(17, file.Places[0].Word6);
        Assert.True(file.Clocks[0].DoublesDuration);
        Assert.Equal(DaggerfallQbnSection.Place, file.Clocks[0].EndpointASection);
        Assert.True(file.Foes[0].IsClass);
        Assert.Equal(17, file.Foes[0].ClassIndex);
        Assert.Equal(Hash("started"), file.States[1].Hash);
        Assert.Equal(12, file.Actions[0].Opcode);
        Assert.Equal(1, file.Actions[0].Owner!.RecordIndex);
        Assert.Equal(DaggerfallQbnSection.Clock, (DaggerfallQbnSection)file.Actions[0].Operands[1].Section);

        // Every named record leads with its own index; the record bytes are kept whole.
        Assert.All(DaggerfallQbnSections.Named.SelectMany(s => file.NamedRecords(s)),
            r => Assert.Equal(r.Index, r.StoredIndex));
        Assert.Equal(19, file.Items[1].Raw.Length);
        Assert.Equal(87, file.RecordBytes(DaggerfallQbnSection.Action, 1).Length);
    }

    [Fact]
    public void Parse_ReorderedSections_DecodeIdentically_AndOnlyTheOrderIsReported()
    {
        var writer = ParseOk(Build(Sample()));
        var reordered = ParseOk(Build(Sample(), order:
        [
            DaggerfallQbnSection.Action, DaggerfallQbnSection.State, DaggerfallQbnSection.Item, DaggerfallQbnSection.Npc,
            DaggerfallQbnSection.Place, DaggerfallQbnSection.Clock, DaggerfallQbnSection.Foe,
            DaggerfallQbnSection.Unused1, DaggerfallQbnSection.Unused5
        ]));

        Assert.Equal(60, reordered.Offsets[(int)DaggerfallQbnSection.Action]);
        Assert.Equal(250, reordered.Offsets[(int)DaggerfallQbnSection.Item]);
        foreach (var section in DaggerfallQbnSections.Named)
        {
            Assert.Equal(writer.NamedRecords(section).Select(r => r.Raw.ToArray()),
                reordered.NamedRecords(section).Select(r => r.Raw.ToArray()));
        }

        Assert.Equal(writer.Actions.Select(a => a.Raw.ToArray()), reordered.Actions.Select(a => a.Raw.ToArray()));
        Assert.Equal(writer.MessageReferences, reordered.MessageReferences);

        // The control: the writer-order file reports nothing; the reordered one reports the order and nothing else.
        Assert.Empty(writer.Diagnostics);
        var order = Assert.Single(reordered.Diagnostics);
        Assert.Equal(DaggerfallQbnDiagnosticKind.SectionOrder, order.Kind);
        Assert.Contains("section 0 is at 250", order.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RefusesAGapAnOverlapATruncationAndTrailingBytes()
    {
        var file = Build(Sample());
        ParseOk(file);

        // A byte inserted after the items, with every later offset moved past it, leaves a one-byte gap.
        byte[] gap = [.. file[..98], 0, .. file[98..]];
        foreach (var s in new[] { 1, 3, 4, 5, 6, 7, 8, 9 })
        {
            var offset = BinaryPrimitives.ReadInt16LittleEndian(gap.AsSpan(0x24 + 2 * s));
            gap = WithWord(gap, 0x24 + 2 * s, (short)(offset + 1));
        }

        var gapError = Refused(gap);
        Assert.Contains("section 4 starts at 99", gapError, StringComparison.Ordinal);
        Assert.Contains("gap of 1 byte", gapError, StringComparison.Ordinal);

        var overlap = Refused(WithWord(file, 0x24 + 2 * 4, 97));
        Assert.Contains("section 4 starts at 97, overlapping", overlap, StringComparison.Ordinal);

        var truncated = Refused(file[..^1]);
        Assert.Contains("section 8 (2 record(s)) runs to byte 379, past the 378-byte file", truncated,
            StringComparison.Ordinal);

        var trailing = Refused([.. file, 0]);
        Assert.Contains("1 byte(s) follow the last section", trailing, StringComparison.Ordinal);

        Assert.Contains("shorter than the 60-byte QBN header", Refused(file[..59]), StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RefusesANegativeCount_ButAcceptsAnyOffsetOnAnEmptySection()
    {
        var file = Build(Sample());

        Assert.Contains("section 1 declares a negative record count, -1",
            Refused(WithWord(file, 0x10 + 2 * 1, -1)), StringComparison.Ordinal);

        // The near miss: the empty sections 1, 2 and 5 may point anywhere (sections 1 and 5 retail sit at the next
        // written section, section 2 at 0). Only the writer-order check notices.
        var wild = WithWord(WithWord(WithWord(file, 0x24 + 2 * 1, 0x7FFF), 0x24 + 2 * 5, -100), 0x24 + 2 * 2, 500);
        var parsed = ParseOk(wild);
        Assert.Equal(DaggerfallQbnDiagnosticKind.SectionOrder, Assert.Single(parsed.Diagnostics).Kind);
        Assert.Equal(2, parsed.Actions.Count);
    }

    [Fact]
    public void Parse_SymbolTable_EndsInAFull27ByteTerminator()
    {
        byte[] terminator = [0, .. Enumerable.Repeat((byte)0xAB, 26)];
        var file = Build(Sample(), [Symbol("letter", 0, 0), Symbol("qgiver", 3, 0)], terminator: terminator);

        var parsed = ParseOk(file);
        Assert.Equal(460, file.Length);
        Assert.Equal(379u, parsed.SymbolTableOffset);
        Assert.Equal(1, parsed.HeaderFlags);
        Assert.Equal(["letter", "qgiver"], parsed.Symbols.Select(s => s.Name));
        Assert.Equal(406, parsed.Symbols[1].Offset);
        Assert.Equal(3, parsed.Symbols[1].SectionByte);
        Assert.Equal(27, parsed.SymbolTerminator.Length);
        Assert.Equal(0xAB, parsed.SymbolTerminator.Span[26]);
        Assert.Empty(parsed.Diagnostics);

        // A reader that stopped at the terminator's first byte would leave 26 bytes over; one that did not demand the
        // whole terminator would accept a short one.
        Assert.Contains("no full 27-byte terminator", Refused(file[..^1]), StringComparison.Ordinal);
        Assert.Contains("1 byte(s) follow the symbol table's terminator", Refused([.. file, 0]),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_SymbolTable_ReportsUnterminatedNamesBadTargetsAndADisagreeingFlag()
    {
        var file = Build(Sample(),
            [Symbol("abcdefghijklmnopqrst", 0, 0), Symbol("ghost", 9, 7), Symbol("act", 8, 0)]);

        var parsed = ParseOk(file);
        Assert.Equal("abcdefghijklmnopqrst", parsed.Symbols[0].Name);
        Assert.False(parsed.Symbols[0].NameTerminated);
        Assert.Equal(
            [
                DaggerfallQbnDiagnosticKind.SymbolNameUnterminated, DaggerfallQbnDiagnosticKind.SymbolOutOfRange,
                DaggerfallQbnDiagnosticKind.SymbolOutOfRange
            ],
            Kinds(parsed));

        // Byte 0x0F is 1 exactly when a table is present (232/232 retail); clearing it is reported, not refused.
        var cleared = (byte[])file.Clone();
        cleared[0x0F] = 0;
        Assert.Contains(DaggerfallQbnDiagnosticKind.SymbolFlagDisagrees, Kinds(ParseOk(cleared)));
        Assert.DoesNotContain(DaggerfallQbnDiagnosticKind.SymbolFlagDisagrees, Kinds(parsed));
    }

    [Fact]
    public void Parse_FlagsAPopulatedUnusedSection_AndKeepsItsRecordsRaw()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Unused5] = [Enumerable.Repeat((byte)7, 16).ToArray()];

        var parsed = ParseOk(Build(sections));

        Assert.Equal(1, parsed.Counts[5]);
        Assert.Equal(Enumerable.Repeat((byte)7, 16), parsed.RecordBytes(DaggerfallQbnSection.Unused5, 0).ToArray());
        var flagged = Assert.Single(parsed.Diagnostics);
        Assert.Equal(DaggerfallQbnDiagnosticKind.UnusedSectionPopulated, flagged.Kind);
        Assert.Contains("section 5 holds 1 record(s)", flagged.Message, StringComparison.Ordinal);
        Assert.Empty(parsed.NamedRecords(DaggerfallQbnSection.Unused5));
    }

    [Fact]
    public void Operands_ResolveInTheLoadersOrder_WithNegation()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(52, 5, -1, Reference(9, 0), Reference(9, 1, true), Immediate(-1), Absent(9, -2), Absent(3))
        ];

        var operands = ParseOk(Build(sections)).Actions[0].Operands;

        Assert.Equal(5, operands.Count);
        Assert.Equal(DaggerfallQbnOperandKind.Reference, operands[0].Kind);
        Assert.False(operands[0].IsNegated);
        Assert.Equal((9, 1), (operands[1].Section, operands[1].RecordIndex));
        Assert.True(operands[1].IsNegated);

        // The marker is tested before the -1/-2 values, so an immediate -1 stays an immediate.
        Assert.Equal(DaggerfallQbnOperandKind.Immediate, operands[2].Kind);
        Assert.Equal(-1, operands[2].StoredValue);
        Assert.Equal(DaggerfallQbnOperandKind.AbsentListEntry, operands[3].Kind);
        Assert.Equal(0x9FEu, operands[3].PackedReference);
        Assert.Equal(DaggerfallQbnOperandKind.Absent, operands[4].Kind);
        Assert.Equal(0x3FFu, operands[4].PackedReference);
    }

    [Fact]
    public void Operands_TakeTheirTargetFromThePackedReference_AndReportTheStoredWordsThatDisagree()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(52, 5, -1,
                Operand(0, 0x901, 3, 1),
                Operand(0, 0x901, 9, 257),
                Operand(0, 0x901, 9, 0),
                Operand(0, 0x905, 9, 5),
                Operand(0, 0xFFFFFF01, -1, 1)),
            ActionRecord(12, 2, -1, Reference(9, 0), Operand(0, 0x800, 8, 0))
        ];

        var parsed = ParseOk(Build(sections));
        var operands = parsed.Actions[0].Operands;

        // Section 9 from the packed word although +5 says 3; index 1 although +7 says 257.
        Assert.Equal((9, 1), (operands[0].Section, operands[0].RecordIndex));
        Assert.Equal(3, operands[0].StoredSection);
        Assert.Equal((9, 1), (operands[1].Section, operands[1].RecordIndex));

        // Arithmetic shift: 0xFFFFFF01 is section -1 (a logical shift would give 16,777,215).
        Assert.Equal(-1, operands[4].Section);

        Assert.Equal(
            [
                DaggerfallQbnDiagnosticKind.OperandSectionDisagrees, DaggerfallQbnDiagnosticKind.OperandIndexAliases,
                DaggerfallQbnDiagnosticKind.OperandIndexDisagrees, DaggerfallQbnDiagnosticKind.OperandIndexOutOfRange,
                DaggerfallQbnDiagnosticKind.OperandSectionInvalid, DaggerfallQbnDiagnosticKind.OperandSectionInvalid
            ],
            Kinds(parsed));
        Assert.Contains("aliases to 1", parsed.Diagnostics[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OperandCount_IsCountDats_AndTheResidueSlotsResolve()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.State] =
            [State(0, false, 0, Hash("timer")), State(1, false, 0, Hash("a")), State(2, false, 0, Hash("b"))];
        var residue = Reference(9, 2);
        sections[DaggerfallQbnSection.Action] =
            [ActionRecord(7, 2, -1, Reference(9, 0), Reference(9, 1), residue, Absent(9, -2), Immediate(5))];
        var file = Build(sections);

        // The baked 1.07 table gives op 7 five operands, as COUNT.DAT does: slots 2..4 are residue the game resolves.
        var parsed = ParseOk(file);
        var action = parsed.Actions[0];
        Assert.Equal(2, action.FileOperandCount);
        Assert.Equal(5, action.EffectiveOperandCount);
        Assert.False(action.Operands[1].IsResidue);
        Assert.True(action.Operands[2].IsResidue);
        Assert.Equal((DaggerfallQbnOperandKind.Reference, 9, 2),
            (action.Operands[2].Kind, action.Operands[2].Section, action.Operands[2].RecordIndex));
        Assert.Equal(DaggerfallQbnOperandKind.AbsentListEntry, action.Operands[3].Kind);
        var differs = Assert.Single(parsed.Diagnostics);
        Assert.Equal(DaggerfallQbnDiagnosticKind.OperandCountDiffers, differs.Kind);
        Assert.Contains("slots 2..4 are residue the game resolves", differs.Message, StringComparison.Ordinal);

        // The near miss: a COUNT.DAT that agrees with the file stops at two operands, and the table reports the override.
        var countDat = Encoding.Latin1.GetBytes(SteamCountDat);
        countDat[7] = (byte)'2';
        var overridden = DaggerfallQbnOpcodes.FromCountDat(countDat);
        var table = Assert.Single(overridden.Diagnostics);
        Assert.Equal(DaggerfallQbnDiagnosticKind.CountTableDiffers, table.Kind);
        var short2 = ParseOk(file, overridden).Actions[0];
        Assert.Equal(2, short2.Operands.Count);
        Assert.Equal(residue, short2.SlotBytes(2).ToArray());
    }

    [Fact]
    public void Opcodes_OutsideTheTable_FallBackToTheClampedFileCount()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Action] = [ActionRecord(88, 7, -1)];

        var parsed = ParseOk(Build(sections));

        Assert.Equal(5, parsed.Actions[0].EffectiveOperandCount);
        Assert.Equal(
            [DaggerfallQbnDiagnosticKind.OpcodeOutsideTable, DaggerfallQbnDiagnosticKind.OperandCountOutOfRange],
            Kinds(parsed));

        // Op 87 exists in 1.07 (five operands) but not in 1.0's 87-entry table.
        sections[DaggerfallQbnSection.Action] = [ActionRecord(87, 5, -1, Reference(9, 0), Reference(7, 0))];
        Assert.Empty(ParseOk(Build(sections)).Diagnostics);
        Assert.Equal([DaggerfallQbnDiagnosticKind.OpcodeOutsideTable],
            Kinds(ParseOk(Build(sections), DaggerfallQbnOpcodes.ForBuild(DaggerfallQbnBuild.Release10))));
    }

    [Fact]
    public void MessageWord_MinusOneIsNone_Bit15IsEngineText_ElseAQuestMessage()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(51, 1, -1, Reference(9, 0)),
            ActionRecord(51, 1, 1000, Reference(9, 0)),
            ActionRecord(51, 1, unchecked((short)0x8258), Reference(9, 0)),
            ActionRecord(51, 1, 0x7FFF, Reference(9, 0))
        ];

        var actions = ParseOk(Build(sections)).Actions;

        Assert.Equal((DaggerfallQbnMessageKind.None, -1), (actions[0].MessageKind, actions[0].MessageId));
        Assert.Equal((DaggerfallQbnMessageKind.Quest, 1000), (actions[1].MessageKind, actions[1].MessageId));
        Assert.Equal((DaggerfallQbnMessageKind.EngineText, 600), (actions[2].MessageKind, actions[2].MessageId));
        // The near miss: 0x7FFF lacks bit 15, so it is a quest message, not engine text 32,767.
        Assert.Equal((DaggerfallQbnMessageKind.Quest, 32767), (actions[3].MessageKind, actions[3].MessageId));
    }

    [Fact]
    public void MessageReferences_CoverActionsOpcodeSlotsAndRecordFields_WithZeroAsNone()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castfort"), 1060)];
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(51, 1, 1001, Reference(9, 0)),
            ActionRecord(23, 3, -1, Reference(9, 0), Immediate(1019), Immediate(0)),
            ActionRecord(29, 4, -1, Absent(9), Reference(9, 0), Reference(9, 1), Immediate(1000)),
            ActionRecord(38, 2, -1, Reference(9, 0), Immediate(1005)),
            ActionRecord(12, 2, -1, Reference(9, 1), Reference(6, 0))
        ];

        var references = ParseOk(Build(sections)).MessageReferences;

        Assert.Equal(
            [
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.Action, 0, 1001),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.LogEntry, 1, 1019),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.Prompt, 2, 1000),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.RumorMill, 3, 1005),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.ItemMessage2, 0, 1010),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.NpcMessage1, 0, 1050),
                new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.PlaceMessage2, 0, 1060)
            ],
            references);
    }

    [Fact]
    public void Clocks_KindSelectsTheEndpoints_And0x100And0x200MakeThemNpcs()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Clock] =
        [
            Clock(0, 0x0200, 3, Hash("c0")),
            Clock(1, 0x0100, 2, Hash("c1"), (0, 7)),
            Clock(2, 0x0001, 0, Hash("c2"), (99, 99), (60, 120)),
            Clock(3, 0x0000, 6, Hash("c3")),
            Clock(4, 0x0000, 5, Hash("c4"), (3, 0)),
            Clock(5, 0x0010, 1, Hash("orphan"), minutes: (30, 0))
        ];
        sections[DaggerfallQbnSection.State] =
        [
            State(0, false, 0, Hash("c0")), State(1, false, 0, Hash("c1")), State(2, false, 0, Hash("c2")),
            State(3, false, 0, Hash("c3")), State(4, false, 0, Hash("c4"))
        ];
        sections[DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))];

        var parsed = ParseOk(Build(sections));
        var clocks = parsed.Clocks;

        // Kind 3: A and B; 0x200 makes B the NPC while A stays a place. Kind 2: A only, and 0x100 makes it the NPC.
        Assert.True(clocks[0].UsesEndpointA && clocks[0].UsesEndpointB);
        Assert.Equal((DaggerfallQbnSection.Place, DaggerfallQbnSection.Npc),
            (clocks[0].EndpointASection, clocks[0].EndpointBSection));
        Assert.True(clocks[1].UsesEndpointA);
        Assert.False(clocks[1].UsesEndpointB);
        Assert.Equal(DaggerfallQbnSection.Npc, clocks[1].EndpointASection);

        // Kind 0 uses neither endpoint: its stored 99s are residue and draw no range diagnostic.
        Assert.False(clocks[2].UsesEndpointA);
        Assert.Equal((60, 120), (clocks[2].Minutes1, clocks[2].Minutes2));
        Assert.True(clocks[5].DoublesDuration);

        Assert.Equal(
            [
                DaggerfallQbnDiagnosticKind.ClockKindUnknown, DaggerfallQbnDiagnosticKind.ClockEndpointOutOfRange,
                DaggerfallQbnDiagnosticKind.ClockWithoutState
            ],
            Kinds(parsed));
        Assert.Contains("C4: endpoint A is L3", parsed.Diagnostics[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Npcs_ScopeAnyNonZeroOtherThan0xFFIsRemote_And0x200WinsOverMale()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Npc] =
        [
            Npc(0, 0x0000, 21, 0, Hash("n0")),
            Npc(1, 0x00FF, -1, 94, Hash("n1")),
            Npc(2, 0x008C, -2, 6, Hash("n2")),
            Npc(3, 0x0601, -8, 393, Hash("n3")),
            Npc(4, 0x0401, -5, 2, Hash("n4")),
            Npc(5, 0xF201, -9, 0, Hash("n5")),
            Npc(6, 0x0101, 0, 0, Hash("n6"))
        ];

        var npcs = ParseOk(Build(sections)).Npcs;

        Assert.Equal(
            [
                DaggerfallQbnNpcScope.Local, DaggerfallQbnNpcScope.Random, DaggerfallQbnNpcScope.Remote,
                DaggerfallQbnNpcScope.Remote, DaggerfallQbnNpcScope.Remote, DaggerfallQbnNpcScope.Remote,
                DaggerfallQbnNpcScope.Remote
            ],
            npcs.Select(n => n.Scope));
        Assert.Equal(0x8C, npcs[2].ScopeByte);
        Assert.Equal(
            [
                DaggerfallQbnSex.Random, DaggerfallQbnSex.Random, DaggerfallQbnSex.Random, DaggerfallQbnSex.Female,
                DaggerfallQbnSex.Male, DaggerfallQbnSex.Female, DaggerfallQbnSex.Random
            ],
            npcs.Select(n => n.Sex));
        Assert.Equal(
            [
                DaggerfallQbnNpcKind.Group, DaggerfallQbnNpcKind.Faction, DaggerfallQbnNpcKind.FactionType,
                DaggerfallQbnNpcKind.Individual, DaggerfallQbnNpcKind.Other, DaggerfallQbnNpcKind.Other,
                DaggerfallQbnNpcKind.Group
            ],
            npcs.Select(n => n.KindClass));
        Assert.Equal(15, npcs[5].RuntimeNibble);
        Assert.True(npcs[6].ModeBit);
        Assert.False(npcs[3].ModeBit);
    }

    [Fact]
    public void HashLookups_ReturnEveryMatch_InTheGamesOrder()
    {
        var dup = Hash("dup");
        var sections = Sample();
        sections[DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, dup)];
        sections[DaggerfallQbnSection.Npc] = [Npc(0, 1, 21, 0, dup)];
        sections[DaggerfallQbnSection.Place] = [Place(0, 1, 0, -1, 0, dup)];
        sections[DaggerfallQbnSection.Foe] = [Foe(0, 3, 1, dup)];
        sections[DaggerfallQbnSection.Clock] = [Clock(0, 0, 1, dup, minutes: (10, 0))];
        sections[DaggerfallQbnSection.State] =
        [
            State(0, true, 25, 0x7E), State(1, false, 0, Hash("other")), State(2, true, 42, 0x7E),
            State(3, false, 0, dup)
        ];
        sections[DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 1))];

        var parsed = ParseOk(Build(sections));

        // qkey's order is items, places, NPCs, foes, clocks; section order would put the NPC before the place.
        Assert.Equal(
            [
                DaggerfallQbnSection.Item, DaggerfallQbnSection.Place, DaggerfallQbnSection.Npc, DaggerfallQbnSection.Foe,
                DaggerfallQbnSection.Clock
            ],
            parsed.FindByHash(dup).Select(r => r.Section));

        // A duplicated state hash (retail: 0x7E in 8 files) gives both; clock expiry sets the first. States are never
        // part of the macro lookup.
        Assert.Equal([0, 2], parsed.FindStatesByHash(0x7E).Select(s => s.Index));
        Assert.Equal(0x7Eu, Hash("~"));
        Assert.Empty(parsed.FindByHash(0x7E));
        Assert.Empty(parsed.Diagnostics);
    }

    [Fact]
    public void Chance_Op9ReadsSlot3sSectionWord_Op87ReadsItsValue()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(9, 5, -1, Reference(9, 0), Reference(7, 0), Immediate(30), Immediate(99, 40), Immediate(3)),
            ActionRecord(87, 5, -1, Reference(9, 0), Reference(7, 0), Immediate(50), Immediate(5, 0), Immediate(10)),
            ActionRecord(51, 1, -1, Reference(9, 0))
        ];

        var actions = ParseOk(Build(sections)).Actions;

        Assert.True(actions[0].TryGetChance(out var create));
        Assert.Equal(40, create);
        Assert.Equal(99, actions[0].Operands[3].StoredValue);
        Assert.True(actions[1].TryGetChance(out var send));
        Assert.Equal(5, send);
        Assert.Equal(0, actions[1].Operands[3].StoredSection);
        Assert.False(actions[2].TryGetChance(out _));
    }

    [Fact]
    public void Chance_Op84ReadsSlot3sValue_NotTheSectionWordOp9Reads()
    {
        // S0000977 #7's slots as retail stores them (the 2026-10-14 verifier's raw dump): owner state 3, then the
        // immediates 386 (sound), 5 (minutes) and 25 (chance), each with a +5 word of 0, and past COUNT.DAT's four
        // operands a slot 4 immediate -1 whose +5 word is -1.
        var sections = Sample();
        sections[DaggerfallQbnSection.State] =
        [
            State(0, false, 0, Hash("timer")), State(1, false, 0, Hash("started")), State(2, false, 0, Hash("s2")),
            State(3, false, 0, Hash("s3"))
        ];
        sections[DaggerfallQbnSection.Action] =
        [
            ActionRecord(84, 4, -1, Reference(9, 3), Immediate(386), Immediate(5), Immediate(25), Immediate(-1, -1)),
            ActionRecord(9, 5, -1, Reference(9, 0), Reference(7, 0), Immediate(5), Immediate(25), Immediate(3))
        ];

        var parsed = ParseOk(Build(sections));
        var playSound = parsed.Actions[0];

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(4, playSound.EffectiveOperandCount);
        Assert.True(playSound.TryGetChance(out var chance));
        Assert.Equal(25, chance);

        // The near miss: the +5 word op 9 reads (and daggerfall-unity prints, "play sound vengence 5 0") holds 0 here,
        // and op 9 given the same slot bytes does read 0.
        Assert.Equal(0, playSound.Operands[3].StoredSection);
        Assert.True(parsed.Actions[1].TryGetChance(out var create));
        Assert.Equal(0, create);
    }

    [Fact]
    public void Records_ReportAMisnumberedRecordAndAnUnknownPlaceScope()
    {
        var sections = Sample();
        sections[DaggerfallQbnSection.Item] = [Item(3, 0, 9, 5, Hash("letter")), Item(1, 2, -1, -1, Hash("gold"))];
        sections[DaggerfallQbnSection.Place] = [Place(0, 3, 0, 0, 0, Hash("castfort"))];

        var parsed = ParseOk(Build(sections));

        Assert.Equal(DaggerfallQbnPlaceScope.Unknown, parsed.Places[0].Scope);
        Assert.True(parsed.Items[1].IsLevelGold);
        Assert.Equal(
            [DaggerfallQbnDiagnosticKind.RecordIndexMismatch, DaggerfallQbnDiagnosticKind.PlaceScopeUnknown],
            Kinds(parsed));
        Assert.Contains("I0 leads with index 3", parsed.Diagnostics[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_Throws_WhereTryParseRefuses()
    {
        var file = Build(Sample());
        Assert.Equal(2, DaggerfallQbnFile.Parse(file, "TEST.QBN").Actions.Count);
        Assert.Throws<InvalidDataException>(() => DaggerfallQbnFile.Parse(file.AsMemory()[..^1], "TEST.QBN"));
    }
}
