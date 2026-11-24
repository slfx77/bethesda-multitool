using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The marks a producer sets on a coded value (RECORD-PANEL-P3 fix list S5) and the code blocks the adapter keeps
///     fixed-width (S3): the schema decoder's enum and flags parts (SchemaRecordDecoder.CodedParts, carried by
///     DecodedNode and DecodedTreePropertyAdapter), Morrowind's flags parts (Tes3RecordLabels.FlagsParts, carried by
///     Tes3ViewEntries.Flags and RecordDetailPropertyAdapter), and a CodeBlock entry. The texts CLI <c>show</c> prints
///     (the node's and the entry's Value) are unchanged by the marks.
/// </summary>
public sealed class CodedValueMarkTests
{
    private static readonly FieldDef ProjectileType = new(PrimType.U16)
    {
        Name = "Type",
        InlineEnum = new EnumDef(null,
        [
            new EnumMember(0, ""),
            new EnumMember(1, "Missile"),
            new EnumMember(2, "Lobber")
        ])
    };

    private static readonly FieldDef ProjectileFlags = new(PrimType.U16)
    {
        Name = "Flags",
        InlineFlags = new FlagsDef(null,
        [
            new FlagMember(1, "Explosion"),
            new FlagMember(2, "Alt. Trigger"),
            new FlagMember(4, "")
        ])
    };

    /// <summary>
    ///     An enum value with a label is "Lobber" and "2"; a value without one (0's empty label, 7 not listed) has no
    ///     mark; flags with every set bit named are "Explosion, Alt. Trigger" and "0x6"; a set bit with an empty label,
    ///     a zero value, a raw value that is not an integer, and a field without enum or flags have none. Near miss: a
    ///     mark for an unnamed code (its "meaning" would be the number again, or a guess).
    /// </summary>
    [Fact]
    public void The_schema_decoder_marks_named_enum_and_flags_values_only()
    {
        Assert.Equal(("Lobber", "2"), SchemaRecordDecoder.CodedParts(ProjectileType, 2L));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(ProjectileType, 0L));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(ProjectileType, 7L));
        Assert.Equal(("Explosion, Alt. Trigger", "0x6"), SchemaRecordDecoder.CodedParts(ProjectileFlags, 6L));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(ProjectileFlags, 0x16L));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(ProjectileFlags, 0L));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(ProjectileFlags, 6f));
        Assert.Equal((null, null), SchemaRecordDecoder.CodedParts(new FieldDef(PrimType.U32), 6L));
    }

    /// <summary>
    ///     A marked top-level schema leaf keeps the decoded text as its value and carries the mark; a link leaf
    ///     carries none. Near miss: the value rewritten to the meaning in the adapter (the decoded text is what the
    ///     tree's other readers see).
    /// </summary>
    [Fact]
    public void The_schema_adapter_carries_the_mark_beside_the_decoded_text()
    {
        var record = new GenericEsmRecord { FormId = 0x0001F00D, RecordType = "PROJ" };
        var rows = DecodedTreePropertyAdapter.Convert(record,
        [
            new DecodedNode
            {
                Label = "Type",
                Value = "Lobber (2)",
                RawValue = 2L,
                CodeMeaning = "Lobber",
                CodeText = "2"
            },
            new DecodedNode
            {
                Label = "Explosion",
                Value = "0x0001ABCD",
                FormId = 0x0001ABCD,
                CodeMeaning = "x",
                CodeText = "y"
            }
        ], null);

        var type = Assert.Single(rows, row => row.Name == "Type");
        Assert.Equal("Lobber (2)", type.Value);
        Assert.Equal("Lobber", type.CodeMeaning);
        Assert.Equal("2", type.CodeText);
        var link = Assert.Single(rows, row => row.Name == "Explosion");
        Assert.Null(link.CodeMeaning);
    }

    /// <summary>
    ///     Morrowind's flags: the entry's value is Tes3RecordLabels.Flags' text, unchanged ("0x0000000A (Essential, Can
    ///     Hold Items)", what <c>show</c> prints), marked with its two parts; through the adapter the panel shows
    ///     "Essential, Can Hold Items" with "0x0000000A" in Advanced. A value with an unnamed bit ("bit 21") carries
    ///     no mark; a zero value is marked "None" beside "0x00000000" (RECORDS-POLISH-1), its text unchanged. Near
    ///     miss: the entry's value changed to the names (a CLI change).
    /// </summary>
    [Fact]
    public void Morrowind_flags_keep_their_text_and_carry_their_parts()
    {
        var entry = Tes3ViewEntries.Flags("Flags", 0x0Au, Tes3RecordLabels.NpcFlags);
        Assert.Equal("0x0000000A (Essential, Can Hold Items)", entry.Value);
        Assert.Equal("Essential, Can Hold Items", entry.CodeMeaning);
        Assert.Equal("0x0000000A", entry.CodeText);
        Assert.Null(Tes3ViewEntries.Flags("Services", 0x00A00000u, Tes3RecordLabels.ServiceFlags).CodeMeaning);
        var zero = Tes3ViewEntries.Flags("Flags", 0u, Tes3RecordLabels.NpcFlags);
        Assert.Equal(("0x00000000", "None", "0x00000000"), (zero.Value, zero.CodeMeaning, zero.CodeText));
        Assert.Null(Tes3ViewEntries.Flags("Flags", null, Tes3RecordLabels.NpcFlags).Value);

        var rows = RecordDetailPropertyAdapter.Convert(Model(entry));
        Assert.Equal("Essential, Can Hold Items", Assert.Single(rows, row => !row.IsAdvanced).Value);
        Assert.Equal("0x0000000A", Assert.Single(rows, row => row.IsAdvanced).Value);
    }

    /// <summary>
    ///     S3: a CodeBlock entry (Morrowind's "Result (stored source)", a result script) becomes a row marked IsCode,
    ///     its text unchanged, so the panel draws it fixed-width as at HEAD; a scalar is not code. Near miss: the code
    ///     block drawn proportional (it was Consolas at HEAD).
    /// </summary>
    [Fact]
    public void A_code_block_stays_code()
    {
        var rows = RecordDetailPropertyAdapter.Convert(Model(
            new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.CodeBlock,
                Label = "Result (stored source)",
                Value = "Journal MV_DeadTaxman 30\nChoice \"Yes\" 1"
            },
            RecordDetailHelpers.Scalar("Speaker", "Socucius Ergalla")));

        var code = Assert.Single(rows, row => row.Name == "Result (stored source)");
        Assert.True(code.IsCode);
        Assert.Equal("Journal MV_DeadTaxman 30\nChoice \"Yes\" 1", code.Value);
        Assert.False(Assert.Single(rows, row => row.Name == "Speaker").IsCode);
    }

    private static RecordDetailModel Model(params RecordDetailEntry[] entries) => new()
    {
        RecordSignature = "NPC_",
        FormId = 1,
        Sections =
        [
            new RecordDetailSection
            {
                Title = "Identity",
                Entries = entries
            }
        ]
    };
}
