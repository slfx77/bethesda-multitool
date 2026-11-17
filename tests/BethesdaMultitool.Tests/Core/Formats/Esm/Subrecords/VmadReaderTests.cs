using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Subrecords;

/// <summary>
///     VMAD-DECODE: the VMAD reader on payloads written field by field (<see cref="VmadTestBytes" />), each case
///     worked by hand from the layout (xEdit's definitions measured on the retail masters, VMAD-PAPYRUS design D2, D3)
///     and each naming the wrong reading it catches.
/// </summary>
public sealed class VmadReaderTests
{
    private static readonly int[] ExpectedIntArray = [1, 2, 3];

    private static readonly string[] ExpectedStringArray = ["x", "y"];

    private static readonly byte[] ExpectedBoolArray = [1, 0];

    private static readonly byte[] ExpectedTrailingUnknown = [3, 0];

    private static readonly byte[] LittleEndianStageWord = [0xC8, 0x00, 0x00, 0x00];

    private static readonly byte[] BigEndianStageWord = [0x00, 0x00, 0x00, 0xC8];

    private static readonly byte[] PcPhaseHead = [0x02, 0x03, 0x00, 0x00, 0x00, 0x01];

    private static readonly byte[] Xbox360PhaseHead = [0x02, 0x00, 0x00, 0x00, 0x03, 0x01];

    private static VmadLayout Skyrim => VmadLayout.For(BethesdaGame.Skyrim)!;

    private static VmadLayout Fallout4 => VmadLayout.For(BethesdaGame.Fallout4)!;

    private static VmadLayout Fallout76 => VmadLayout.For(BethesdaGame.Fallout76)!;

    private static VmadLayout Starfield => VmadLayout.For(BethesdaGame.Starfield)!;

    [Fact]
    public void Only_the_four_Papyrus_games_have_a_layout()
    {
        // Near miss: a layout for every TES4-family game would read New Vegas bytes that are no VMAD.
        Assert.Null(VmadLayout.For(BethesdaGame.FalloutNewVegas));
        Assert.Null(VmadLayout.For(BethesdaGame.Oblivion));
        Assert.Null(VmadLayout.For(BethesdaGame.Morrowind));
        Assert.Equal(BethesdaGame.Starfield, Starfield.Game);
    }

    [Fact]
    public void Skyrim_format2_object_reads_unused_alias_formid()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 1).Property("P", 1)
            .Raw(0x00, 0x00, 0xFF, 0xFF, 0x14, 0x00, 0x00, 0x00).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: format 1's order (FormID first) reads FormID 0xFFFF0000 and alias 0x14.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var value = Assert.IsType<VmadObjectValue>(Single(data).Value);
        Assert.Equal(0x14u, value.FormId);
        Assert.Equal((short)-1, value.Alias);
    }

    [Fact]
    public void Skyrim_format1_object_reads_formid_first()
    {
        var payload = new VmadTestBytes().Header(4, 1, 1).Script("S", 0, 1).Property("P", 1)
            .Raw(0x14, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: format 2's order reads FormID 5 and alias 0.
        var value = Assert.IsType<VmadObjectValue>(Single(data).Value);
        Assert.Equal(0x14u, value.FormId);
        Assert.Equal((short)5, value.Alias);
        Assert.Equal((short)1, data.ObjectFormat);
    }

    [Fact]
    public void Every_Skyrim_scalar_and_array_type()
    {
        var bytes = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 9)
            .Property("Text", 2).Str("abc")
            .Property("Number", 3).Int32(-7)
            .Property("Fraction", 4).Single(0.33f)
            .Property("Flag", 5).Byte(1)
            .Property("Objects", 11).UInt32(2).ObjectV2(0x100).ObjectV2(0x200, 3)
            .Property("Texts", 12).UInt32(2).Str("x").Str("y")
            .Property("Numbers", 13).UInt32(3).Int32(1).Int32(2).Int32(3)
            .Property("Fractions", 14).UInt32(1).Single(0.5f)
            .Property("Flags", 15).UInt32(2).Byte(1).Byte(0);
        var payload = bytes.ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: any element read one byte short or long desynchronizes everything after it.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        Assert.Equal(payload.Length, data.BytesRead);
        var properties = Assert.Single(data.Scripts).Properties;
        Assert.Equal("abc", Assert.IsType<VmadStringValue>(properties[0].Value).Text);
        Assert.Equal(-7, Assert.IsType<VmadIntValue>(properties[1].Value).Value);
        Assert.Equal(0.33f, Assert.IsType<VmadFloatValue>(properties[2].Value).Value);
        Assert.Equal((byte)1, Assert.IsType<VmadBoolValue>(properties[3].Value).Stored);
        var objects = Assert.IsType<VmadArrayValue>(properties[4].Value).Elements.Cast<VmadObjectValue>().ToList();
        Assert.Equal(0x200u, objects[1].FormId);
        Assert.Equal((short)3, objects[1].Alias);
        Assert.Equal(ExpectedStringArray, Elements<VmadStringValue>(properties[5]).Select(v => v.Text).ToArray());
        Assert.Equal(ExpectedIntArray, Elements<VmadIntValue>(properties[6]).Select(v => v.Value).ToArray());
        Assert.Equal(0.5f, Assert.Single(Elements<VmadFloatValue>(properties[7])).Value);
        Assert.Equal(ExpectedBoolArray, Elements<VmadBoolValue>(properties[8]).Select(v => v.Stored).ToArray());
        Assert.Equal(VmadPropertyType.BoolArray, properties[8].Type);
    }

    [Fact]
    public void Struct_types_are_Fallout4_and_later_only()
    {
        // Version 5 and format 2 are valid for both games, so only the property type can decide.
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 1).Property("P", 7)
            .UInt32(1).Property("M", 3).Int32(5).ToArray();

        var fallout4 = VmadReader.Read(payload, "ACTI", Fallout4, false);
        var skyrim = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: a reader that takes structs for every game reads Skyrim's bytes as a Fallout 4 struct.
        Assert.Equal(VmadReadStatus.Complete, fallout4.Status);
        var member = Assert.Single(Assert.IsType<VmadStructValue>(Single(fallout4).Value).Members);
        Assert.Equal(5, Assert.IsType<VmadIntValue>(member.Value).Value);
        Assert.Equal(VmadReadStatus.Partial, skyrim.Status);
        // Header 4 + script count 2, script "S" 3 + status 1 + count 2, property "P" 3 + type 1 + status 1: the value
        // that fails starts at byte 17. No script completed, so what is shown ends after the script count (byte 6)
        // and the unread bytes run from there: shown elements plus unread bytes are the whole subrecord.
        Assert.Equal("property type 7 is not decoded for Skyrim at byte 17", skyrim.Problem);
        Assert.Equal(6, skyrim.BytesRead);
        Assert.Equal(payload[6..], skyrim.Unread);
        Assert.Empty(skyrim.Scripts);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(16)]
    public void Variable_types_are_refused(int type)
    {
        // Type 6 then an Int32 property: xEdit's Fallout 4 reading of 6 as nothing would take the next property's
        // name length as the following property and mis-read everything after it.
        var payload = new VmadTestBytes().Header(6, 2, 1).Script("S", 0, 2).Property("V", (byte)type)
            .Property("N", 3).Int32(9).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Fallout4, false);

        Assert.Equal(VmadReadStatus.Partial, data.Status);
        // Header 6, script "S" 6, property "V" 5: the value starts at byte 17.
        Assert.Equal($"property type {type} is not decoded for Fallout 4 at byte 17", data.Problem);
        Assert.Null(data.Fragments);
    }

    [Fact]
    public void Info_fragments_follow_the_flag_bits()
    {
        var payload = InfoPayload(new VmadTestBytes()).ToArray();

        var data = VmadReader.Read(payload, "INFO", Skyrim, false);

        // Retail INFO 0x0002C2FB (out/expected-skyrim.txt): bit 0 (Begin) runs Fragment_1, bit 1 (End) Fragment_0.
        // Near miss: a slot taken from the function's number.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var fragments = Assert.IsType<VmadFragments>(data.Fragments);
        Assert.Equal("TIF__0002C2FB", fragments.Script.Name);
        Assert.Collection(fragments.Items,
            begin =>
            {
                Assert.Equal(VmadFragmentSlot.Begin, begin.Slot);
                Assert.Equal("Fragment_1", begin.FunctionName);
            },
            end =>
            {
                Assert.Equal(VmadFragmentSlot.End, end.Slot);
                Assert.Equal("Fragment_0", end.FunctionName);
            });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Quest_stage_is_the_low_half_of_one_word(bool bigEndian)
    {
        var bytes = new VmadTestBytes(bigEndian).Header(5, 2, 0).SByte(2).UInt16(1).Str("QF");
        var wordAt = bytes.Length;
        var payload = bytes.UInt32(200).Int32(0).SByte(1).Str("QF").Str("Fragment_3").UInt16(0).ToArray();

        var data = VmadReader.Read(payload, "QUST", Skyrim, bigEndian);

        // The word as stored: PC C8 00 00 00, Xbox 360 00 00 00 C8. Near miss: the Xbox 360 bytes read as a u16 stage
        // then an s16 give stage 0 (only 543 of 5,108 retail fragments agree that way, design D3).
        Assert.Equal(bigEndian ? BigEndianStageWord : LittleEndianStageWord, payload[wordAt..(wordAt + 4)]);
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var stage = Assert.Single(Assert.IsType<VmadFragments>(data.Fragments).Items);
        Assert.Equal(VmadFragmentSlot.Stage, stage.Slot);
        Assert.Equal(200, stage.Index);
        Assert.Equal(0, stage.EntryIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Scene_phase_index_is_the_low_byte_of_one_word(bool bigEndian)
    {
        var bytes = new VmadTestBytes(bigEndian).Header(5, 2, 0).SByte(2).Byte(0).Str("SF").UInt16(1);
        var headAt = bytes.Length;
        var payload = bytes.Byte(2).UInt32(3).SByte(1).Str("SF").Str("Fragment_0").ToArray();

        var data = VmadReader.Read(payload, "SCEN", Skyrim, bigEndian);

        // The retail pattern of out/x360-keyed.txt: PC 02 03 00 00 00 01, Xbox 360 02 00 00 00 03 01. Near miss: the
        // byte after the flag read as the index gives phase 0 on the console.
        Assert.Equal(bigEndian ? Xbox360PhaseHead : PcPhaseHead, payload[headAt..(headAt + 6)]);
        var phase = Assert.Single(Assert.IsType<VmadFragments>(data.Fragments).Items);
        Assert.Equal(VmadFragmentSlot.PhaseCompletion, phase.Slot);
        Assert.Equal(3, phase.Index);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Perk_index_is_the_low_half_of_one_word(bool bigEndian)
    {
        var payload = new VmadTestBytes(bigEndian).Header(5, 2, 0).SByte(2).Str("PRKF").UInt16(1)
            .UInt32(2).SByte(1).Str("PRKF").Str("Fragment_4").ToArray();

        var data = VmadReader.Read(payload, "PERK", Skyrim, bigEndian);

        // Near miss: a u16 index read first from the Xbox 360 word gives 0 (5 of 9 retail perk fragments only).
        var fragment = Assert.Single(Assert.IsType<VmadFragments>(data.Fragments).Items);
        Assert.Equal(VmadFragmentSlot.Indexed, fragment.Slot);
        Assert.Equal(2, fragment.Index);
    }

    [Fact]
    public void Fallout4_quest_head_with_empty_name_has_no_status_or_properties()
    {
        var payload = new VmadTestBytes().Header(6, 2, 0).SByte(2).UInt16(1).Str("")
            .UInt32(10).Int32(0).SByte(1).Str("Fragments:Quests:QF_X").Str("Fragment_Stage_0010_Item_00")
            .UInt16(0).ToArray();

        var data = VmadReader.Read(payload, "QUST", Fallout4, false);

        // Near miss: a status byte and a property count read after the empty name eat the stage word.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var fragments = Assert.IsType<VmadFragments>(data.Fragments);
        Assert.Equal("", fragments.Script.Name);
        Assert.Empty(fragments.Script.Properties);
        Assert.Equal(10, Assert.Single(fragments.Items).Index);
    }

    [Fact]
    public void Fallout4_quest_head_with_properties()
    {
        var payload = Dn159Payload(new VmadTestBytes()).ToArray();

        var data = VmadReader.Read(payload, "QUST", Fallout4, false);

        // DN159's shape (out/expected-fallout4.txt). Near miss: Skyrim's head (a file name only) would leave the status
        // and property bytes to be read as the first fragment; Skyrim's layout refuses version 6 outright.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var head = Assert.IsType<VmadFragments>(data.Fragments).Script;
        Assert.Equal("Fragments:Quests:QF_DN159_001AB5C5", head.Name);
        var property = Assert.Single(head.Properties);
        Assert.Equal(0x001AB5E4u, Assert.IsType<VmadObjectValue>(property.Value).FormId);
        Assert.Equal(VmadReadStatus.Partial, VmadReader.Read(payload, "QUST", Skyrim, false).Status);
    }

    [Fact]
    public void Quest_aliases()
    {
        var payload = JailQuestAliases(new VmadTestBytes()).ToArray();

        var data = VmadReader.Read(payload, "QUST", Skyrim, false);

        // JailQuest's two alias scripts (out/expected-skyrim.txt). Near miss: an alias read without its version and
        // object format words desynchronizes at its script count and never reaches the second alias.
        Assert.Equal(VmadReadStatus.Complete, data.Status);
        var aliases = Assert.IsType<VmadFragments>(data.Fragments).Aliases;
        Assert.Equal(2, aliases.Count);
        Assert.Equal((short)15, aliases[0].Alias.Alias);
        Assert.Equal("JailQuestPlayerScript", Assert.Single(aliases[0].Scripts).Name);
        Assert.Equal((short)5, aliases[1].Alias.Alias);
        var stage = Assert.Single(Assert.Single(aliases[1].Scripts).Properties);
        Assert.Equal(100, Assert.IsType<VmadIntValue>(stage.Value).Value);
    }

    [Fact]
    public void Fallout76_perk_keeps_trailing_unknown()
    {
        var payload = new VmadTestBytes().Header(6, 2, 0).SByte(2).Script("Fragments:Perks:PRKF_X", 0, 0)
            .UInt16(1).UInt32(0).SByte(1).Str("Fragments:Perks:PRKF_X").Str("Fragment_Entry_00")
            .Raw(0x03, 0x00).ToArray();

        var fallout76 = VmadReader.Read(payload, "PERK", Fallout76, false);
        var fallout4 = VmadReader.Read(payload, "PERK", Fallout4, false);

        // Near miss: the trailing unknown kept for every game (Fallout 4 stores none: 13,697 of 13,697 end exactly).
        Assert.Equal(VmadReadStatus.Complete, fallout76.Status);
        Assert.Equal(ExpectedTrailingUnknown, Assert.IsType<VmadFragments>(fallout76.Fragments).TrailingUnknown);
        // Header 6, extra 1, head "Fragments:Perks:PRKF_X" 24 + status 1 + count 2, fragment count 2, word 4, s8 1,
        // script 24, "Fragment_Entry_00" 19: the two bytes start at 84. The block is dropped whole, so the unread
        // bytes start where it starts (byte 6, after the script count) and hold it with the two bytes.
        Assert.Equal(VmadReadStatus.Partial, fallout4.Status);
        Assert.Equal("2 bytes follow the fragments at byte 84", fallout4.Problem);
        Assert.Equal(6, fallout4.BytesRead);
        Assert.Equal(payload.Length - 6, fallout4.Unread.Length);
        Assert.Null(fallout4.Fragments);
    }

    [Fact]
    public void Starfield_tmlm_reads_indexed_fragments_and_tolerates_none()
    {
        var without = new VmadTestBytes().Header(6, 2, 1).Script("S", 0, 0).ToArray();
        var with = new VmadTestBytes().Header(6, 2, 1).Script("S", 0, 0).SByte(2)
            .Script("Fragments:Terminals:TERM_X", 0, 0).UInt16(1).UInt32(1).SByte(1)
            .Str("Fragments:Terminals:TERM_X").Str("Fragment_TerminalMenu_01").ToArray();

        var none = VmadReader.Read(without, "TMLM", Starfield, false);
        var block = VmadReader.Read(with, "TMLM", Starfield, false);

        // Near miss: TMLM's block taken from Fallout 4's layout, which has none.
        Assert.Equal(VmadReadStatus.Complete, none.Status);
        Assert.Null(none.Fragments);
        Assert.Equal(VmadReadStatus.Complete, block.Status);
        Assert.Equal(1, Assert.Single(Assert.IsType<VmadFragments>(block.Fragments).Items).Index);
        Assert.Equal(VmadReadStatus.Partial, VmadReader.Read(with, "TMLM", Fallout4, false).Status);
    }

    [Fact]
    public void Bytes_after_scripts_on_a_type_without_fragments()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 0).Byte(0).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: the extra byte ignored, which would call a malformed record complete.
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        // Header 6 + script "S" 6: the stray byte is byte 12, and the shown script ends there too.
        Assert.Equal("1 bytes follow the scripts; ACTI has no fragment block in Skyrim's layout at byte 12",
            data.Problem);
        Assert.Equal("S", Assert.Single(data.Scripts).Name);
        Assert.Equal(12, data.BytesRead);
    }

    [Fact]
    public void Version_outside_the_layout()
    {
        var payload = new VmadTestBytes().Header(3, 2, 0).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: version 3 read under version 4's layout, a version no retail master holds.
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        Assert.Equal("VMAD version 3 is not among the versions measured for Skyrim: 4, 5", data.Problem);
        Assert.Equal(0, data.BytesRead);
        Assert.Equal(payload, data.Unread);
    }

    [Fact]
    public void Object_format_outside_the_layout()
    {
        var payload = new VmadTestBytes().Header(6, 1, 0).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Fallout4, false);

        // Near miss: format 1 accepted for Fallout 4 because Skyrim holds it (no Fallout 4 VMAD stores 1).
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        Assert.Equal("object format 1 is not among the formats measured for Fallout 4: 2", data.Problem);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void A_payload_too_short_for_its_header_reports_no_header(int length)
    {
        var payload = new VmadTestBytes().Header(5, 2, 0).ToArray()[..length];

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: version 0 and object format 0 reported as if stored.
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        Assert.Null(data.Version);
        Assert.Null(data.ObjectFormat);
        Assert.Equal($"truncated header: {length} of 4 bytes", data.Problem);
        Assert.Equal(payload, data.Unread);
    }

    [Fact]
    public void Huge_array_count()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 1).Property("P", 13)
            .UInt32(0x7FFFFFFF).Int32(1).ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: a reader that allocates the count before checking it throws out of memory instead.
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        Assert.StartsWith("2147483647 array elements cannot fit", data.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Truncated_string()
    {
        var payload = new VmadTestBytes().Header(5, 2, 2).Script("A", 0, 0).UInt16(10).Raw(0x41, 0x42, 0x43)
            .ToArray();

        var data = VmadReader.Read(payload, "ACTI", Skyrim, false);

        // Near miss: the half-read second script kept as if whole, or the completed first one dropped.
        // Header 6 + script "A" 6: the second script's name (length 10, 3 bytes left) fails at byte 14; the shown
        // first script ends at 12, so the unread bytes are its name length and the three bytes.
        Assert.Equal(VmadReadStatus.Partial, data.Status);
        Assert.Equal("A", Assert.Single(data.Scripts).Name);
        Assert.Equal("truncated: 10 bytes needed, 3 left at byte 14", data.Problem);
        Assert.Equal(12, data.BytesRead);
        Assert.Equal(5, data.Unread.Length);
    }

    [Fact]
    public void A_forced_object_format_reads_the_other_order()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("S", 0, 1).Property("P", 1)
            .ObjectV2(0x14).ToArray();

        var forced = VmadReader.ReadForcingObjectFormat(payload, "ACTI", Skyrim, false, 1);

        // The retail control's reading: format 2's bytes 00 00 FF FF 14 00 00 00 taken FormID first.
        var value = Assert.IsType<VmadObjectValue>(Single(forced).Value);
        Assert.Equal(0xFFFF0000u, value.FormId);
        Assert.Equal((short)2, forced.ObjectFormat);
    }

    /// <summary>INFO 0x0002C2FB's shape: a script without properties, Begin Fragment_1, End Fragment_0.</summary>
    internal static VmadTestBytes InfoPayload(VmadTestBytes bytes)
    {
        return bytes.Header(5, 2, 1).Script("TIF__0002C2FB", 0, 0)
            .SByte(2).Byte(0x03).Str("TIF__0002C2FB")
            .SByte(1).Str("TIF__0002C2FB").Str("Fragment_1")
            .SByte(1).Str("TIF__0002C2FB").Str("Fragment_0");
    }

    /// <summary>DN159's shape: no attached script; the block's script holds one object; two stages.</summary>
    internal static VmadTestBytes Dn159Payload(VmadTestBytes bytes)
    {
        return bytes.Header(6, 2, 0).SByte(2).UInt16(2)
            .Script("Fragments:Quests:QF_DN159_001AB5C5", 0, 1).Property("DN159_Scene01", 1).ObjectV2(0x001AB5E4)
            .UInt32(10).Int32(0).SByte(1).Str("Fragments:Quests:QF_DN159_001AB5C5").Str("Fragment_Stage_0010_Item_00")
            .UInt32(100).Int32(0).SByte(1).Str("Fragments:Quests:QF_DN159_001AB5C5").Str("Fragment_Stage_0100_Item_00")
            .UInt16(0);
    }

    /// <summary>JailQuest's alias scripts: alias 15 (JailQuestPlayerScript), alias 5 (stage 100).</summary>
    internal static VmadTestBytes JailQuestAliases(VmadTestBytes bytes)
    {
        return bytes.Header(5, 2, 0).SByte(2).UInt16(0).Str("QF_EscapeJailQuest_0010D9F4").UInt16(2)
            .ObjectV2(0x0010D9F4, 15).Int16(5).Int16(2).UInt16(1)
            .Script("JailQuestPlayerScript", 0, 1).Property("EscapeHold", 1).ObjectV2(0x0010D9F4, 6)
            .ObjectV2(0x0010D9F4, 5).Int16(5).Int16(2).UInt16(1)
            .Script("defaultsetstagealiasscript", 0, 1).Property("stage", 3).Int32(100);
    }

    private static VmadProperty Single(VmadData data) => Assert.Single(Assert.Single(data.Scripts).Properties);

    private static List<T> Elements<T>(VmadProperty property) where T : VmadValue =>
        Assert.IsType<VmadArrayValue>(property.Value).Elements.Cast<T>().ToList();
}
