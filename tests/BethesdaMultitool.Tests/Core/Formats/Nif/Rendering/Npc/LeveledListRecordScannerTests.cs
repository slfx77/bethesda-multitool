using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class LeveledListRecordScannerTests
{
    [Fact]
    public void Process_PreservesLvldLvlfAndFullLvloEntries()
    {
        var levelOne = BuildLvlo(1, 0x00000C0C, 1, 0x08ED);
        var levelTwenty = BuildLvlo(20, 0x00035E76, 3, 0x1234);
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(
            0x0003ABC0,
            "LVLI",
            false,
            ("EDID", EsmTestRecordBuilder.NullTermString("LL0NPCWeaponLongswordLvl100")),
            ("LVLD", [17]),
            ("LVLF", [2]),
            ("LVLO", levelOne),
            ("LVLO", levelTwenty));

        var leveledList = LeveledListRecordScanner.Process(recordBytes, false, record);

        Assert.NotNull(leveledList);
        Assert.Equal("LL0NPCWeaponLongswordLvl100", leveledList.EditorId);
        Assert.Equal(17, leveledList.ChanceNone);
        Assert.Equal(0x02, leveledList.Flags);
        Assert.False(leveledList.CalculateFromAllLevelsAtOrBelowPlayer);
        Assert.True(leveledList.CalculateForEachItemInCount);
        Assert.Collection(
            leveledList.Entries,
            entry =>
            {
                Assert.Equal((ushort)1, entry.Level);
                Assert.Equal(0x00000C0Cu, entry.FormId);
                Assert.Equal((ushort)1, entry.Count);
            },
            entry =>
            {
                Assert.Equal((ushort)20, entry.Level);
                Assert.Equal(0x00035E76u, entry.FormId);
                Assert.Equal((ushort)3, entry.Count);
            });
    }

    /// <summary>Fallout 76 keeps only the item in LVLO; quantity and minimum level follow as floats.</summary>
    [Fact]
    public void Process_ReadsFallout76EntriesFromTheirOwnFields()
    {
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x00727CB4, "LVLN", false,
            ("EDID", EsmTestRecordBuilder.NullTermString("LCharStorm_LostFaceAndGenderGhoul")),
            ("LVLD", []), ("LVCV", Float(25)), ("LVLF", [1, 0]), ("LLCT", [2]),
            ("LVLO", U32(0x00727CB7)), ("LVOV", Float(0)), ("LVIV", Float(1)), ("LVLV", Float(1)),
            ("LVLO", U32(0x00727CC8)), ("CTDA", new byte[32]), ("LVOV", Float(0)), ("LVIV", Float(2)), ("LVLV", Float(30)));

        var list = LeveledListRecordScanner.Process(recordBytes, false, record);

        Assert.NotNull(list);
        Assert.Equal(25, list.ChanceNone);
        Assert.True(list.CalculateFromAllLevelsAtOrBelowPlayer);
        Assert.Equal(new[] { new LeveledEntry(1, 0x00727CB7, 1), new LeveledEntry(30, 0x00727CC8, 2) }, list.Entries);
    }

    /// <summary>An entry whose numbers are not stored whole, or that may be left out by chance, refuses the list.</summary>
    [Theory]
    [InlineData("LVIV", 1.5f)]
    [InlineData("LVLV", -1f)]
    [InlineData("LVOV", 10f)]
    [InlineData("LVOC", 0f)]
    [InlineData("LVOT", 0f)]
    [InlineData("LVIG", 0f)]
    [InlineData("LVIT", 0f)]
    [InlineData("LVOG", 0f)]
    [InlineData("LVLT", 0f)]
    public void Process_RefusesAFallout76EntryItCannotHold(string signature, float value)
    {
        var fields = new List<(string, byte[])> { ("LVLO", U32(5)), ("LVIV", Float(1)), ("LVLV", Float(1)) };
        if (signature is "LVOC" or "LVOT" or "LVIG" or "LVIT" or "LVOG" or "LVLT")
        {
            fields.Add((signature, U32(9)));
        }
        else
        {
            fields.RemoveAll(field => field.Item1 == signature);
            fields.Add((signature, Float(value)));
        }
        var (recordBytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x10, "LVLI", false, [.. fields]);

        Assert.Null(LeveledListRecordScanner.Process(recordBytes, false, record));
    }

    /// <summary>A global or curve field left empty is no reference; a list whose chance none comes from one is refused.</summary>
    [Fact]
    public void Process_ReadsEmptyFallout76ReferencesAndRefusesAChanceNoneFromAGlobal()
    {
        var (plainBytes, plain) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x11, "LVLN", false,
            ("LVCV", Float(0)), ("LVLG", U32(0)), ("LVLO", U32(5)), ("LVOV", Float(0)), ("LVOC", U32(0)),
            ("LVIV", Float(1)), ("LVIG", U32(0)), ("LVLV", Float(1)), ("LVOG", U32(0)), ("LVLT", U32(0)));
        Assert.Equal(new[] { new LeveledEntry(1, 5, 1) }, LeveledListRecordScanner.Process(plainBytes, false, plain)!.Entries);

        var (globalBytes, global) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x12, "LVLN", false,
            ("LVCV", Float(0)), ("LVLG", U32(0x77)), ("LVLO", U32(5)), ("LVIV", Float(1)), ("LVLV", Float(1)));
        Assert.Null(LeveledListRecordScanner.Process(globalBytes, false, global));
    }

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static byte[] Float(float value) => BitConverter.GetBytes(value);

    private static byte[] BuildLvlo(
        ushort level,
        uint formId,
        ushort count,
        ushort trailingValue)
    {
        var data = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(data, level);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), 0x065D);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), formId);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), count);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), trailingValue);
        return data;
    }
}