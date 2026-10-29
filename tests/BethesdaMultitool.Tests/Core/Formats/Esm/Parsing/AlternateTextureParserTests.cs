using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Wire-format tests for the <c>MODS</c> ("Alternate Textures") subrecord decoder — the most
///     byte-sensitive piece of the alternate-texture feature. Grounded in the confirmed real record:
///     FNV STAT "…AtomicWranglerTall" carries <c>MODS</c> mapping shape <c>BB04:13</c> → TXST
///     <c>0x0016A885</c> → index 1. On an Xbox 360 master only the count is big-endian; the entries stay
///     little-endian (measured 2026-10-22 on the Skyrim, New Vegas and Fallout 3 masters against their PC twins).
/// </summary>
public sealed class AlternateTextureParserTests
{
    private const string Beard = "BeardMustacheCurly:0";

    /// <summary>
    ///     A payload in the measured layout: the count in the record's byte order, every entry field little-endian.
    /// </summary>
    private static byte[] BuildMods(bool bigEndianRecord, params (string Shape, uint Txst, int Index)[] entries)
    {
        return Build(bigEndianRecord, false, entries);
    }

    /// <summary>
    ///     The near miss: every field big-endian, the reading the parser used on Xbox 360 before 2026-10-22.
    /// </summary>
    private static byte[] BuildAllBigEndian(params (string Shape, uint Txst, int Index)[] entries)
    {
        return Build(true, true, entries);
    }

    private static byte[] Build(
        bool countBigEndian, bool entriesBigEndian, (string Shape, uint Txst, int Index)[] entries)
    {
        var buffer = new List<byte>();
        AppendUInt32(buffer, (uint)entries.Length, countBigEndian);
        foreach (var (shape, txst, index) in entries)
        {
            var nameBytes = Encoding.ASCII.GetBytes(shape);
            AppendUInt32(buffer, (uint)nameBytes.Length, entriesBigEndian);
            buffer.AddRange(nameBytes);
            AppendUInt32(buffer, txst, entriesBigEndian);
            AppendUInt32(buffer, unchecked((uint)index), entriesBigEndian);
        }

        return buffer.ToArray();
    }

    private static void AppendUInt32(List<byte> buffer, uint value, bool bigEndian)
    {
        Span<byte> tmp = stackalloc byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(tmp, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tmp, value);
        }

        buffer.AddRange(tmp.ToArray());
    }

    [Theory]
    [InlineData(false)] // PC little-endian
    [InlineData(true)] // Xbox 360: big-endian count, little-endian entries
    public void Parse_DecodesTheAtomicWranglerBillboardEntry(bool bigEndian)
    {
        var mods = BuildMods(bigEndian, ("BB04:13", 0x0016A885u, 1));

        var entries = AlternateTextureParser.Parse(mods, bigEndian);

        var entry = Assert.Single(entries);
        Assert.Equal("BB04:13", entry.ShapeName);
        Assert.Equal(0x0016A885u, entry.TextureSetFormId);
        Assert.Equal(1, entry.Index);
    }

    [Fact]
    public void Parse_ExactBytes_MatchesConfirmedLittleEndianLayout()
    {
        // The literal bytes captured from FalloutNV.esm (PC): count=1, nameLen=7, "BB04:13",
        // TXST 0x0016A885, index 1.
        byte[] mods =
        [
            0x01, 0x00, 0x00, 0x00,
            0x07, 0x00, 0x00, 0x00,
            0x42, 0x42, 0x30, 0x34, 0x3A, 0x31, 0x33, // "BB04:13"
            0x85, 0xA8, 0x16, 0x00,
            0x01, 0x00, 0x00, 0x00
        ];

        var entry = Assert.Single(AlternateTextureParser.Parse(mods, false));
        Assert.Equal("BB04:13", entry.ShapeName);
        Assert.Equal(0x0016A885u, entry.TextureSetFormId);
        Assert.Equal(1, entry.Index);
    }

    [Fact]
    public void Parse_Xbox360Bytes_DecodeTheSkyrimBlackreachOreActivator()
    {
        // ACTI 0x0010FC10 on the Skyrim Xbox 360 master, byte for byte: a big-endian count of 1, then the entry
        // exactly as the PC twin stores it. Read all big-endian, the name length would be 0x15000000 and the list
        // would come back empty.
        byte[] mods =
        [
            0x00, 0x00, 0x00, 0x01,
            0x15, 0x00, 0x00, 0x00,
            .. Encoding.ASCII.GetBytes("MineOreBlackreach02:3"),
            0x93, 0x92, 0x0A, 0x00,
            0x01, 0x00, 0x00, 0x00
        ];

        var entry = Assert.Single(AlternateTextureParser.Parse(mods, true));

        Assert.Equal("MineOreBlackreach02:3", entry.ShapeName);
        Assert.Equal(0x000A9293u, entry.TextureSetFormId);
        Assert.Equal(1, entry.Index);
    }

    [Fact]
    public void Parse_AllBigEndianPayload_OnABigEndianRecord_ReturnsEmpty()
    {
        // The near miss: an all-big-endian payload. Its name length read little-endian is 0x07000000, past the
        // payload, so nothing decodes; a parser that read the entries in the record's byte order would return one.
        var mods = BuildAllBigEndian(("BB04:13", 0x0016A885u, 1));

        Assert.Empty(AlternateTextureParser.Parse(mods, true));
    }

    [Fact]
    public void Parse_NewVegasXbox360List_KeepsTheStoredOrder()
    {
        // HDPT 0x000BCBEF on the New Vegas Xbox 360 master, byte for byte. The PC master stores the same two entries
        // the other way round (0x0009F927 first); the parser returns the source's order and never reorders it.
        var name = Encoding.ASCII.GetBytes(Beard);
        byte[] mods =
        [
            0x00, 0x00, 0x00, 0x02,
            0x14, 0x00, 0x00, 0x00, .. name, 0x25, 0xF9, 0x09, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x14, 0x00, 0x00, 0x00, .. name, 0x27, 0xF9, 0x09, 0x00, 0xFF, 0xFF, 0xFF, 0xFF
        ];
        AlternateTextureEntry[] stored =
        [
            new(Beard, 0x0009F925, 0),
            new(Beard, 0x0009F927, -1)
        ];

        var entries = AlternateTextureParser.Parse(mods, true);

        Assert.Equal(stored, entries.ToArray());
    }

    [Fact]
    public void Parse_MultipleEntries_DecodesEachInOrder()
    {
        var mods = BuildMods(false,
            ("BB04:13", 0x0016A885u, 0),
            ("Sign:02", 0x00ABCDEFu, 3));

        var entries = AlternateTextureParser.Parse(mods, false);

        Assert.Equal(2, entries.Count);
        Assert.Equal("BB04:13", entries[0].ShapeName);
        Assert.Equal(0x0016A885u, entries[0].TextureSetFormId);
        Assert.Equal("Sign:02", entries[1].ShapeName);
        Assert.Equal(0x00ABCDEFu, entries[1].TextureSetFormId);
        Assert.Equal(3, entries[1].Index);
    }

    [Theory]
    [InlineData(0)] // empty
    [InlineData(2)] // just a partial count field
    public void Parse_TooShort_ReturnsEmpty(int length)
    {
        Assert.Empty(AlternateTextureParser.Parse(new byte[length], false));
    }

    [Fact]
    public void Parse_TruncatedEntry_StopsCleanlyWithoutThrowing()
    {
        // A well-formed 2-entry header but the second entry's bytes are cut off mid-payload.
        var full = BuildMods(false, ("BB04:13", 0x0016A885u, 0), ("Cut", 0x11u, 1));
        var truncated = full[..(full.Length - 5)];

        var entries = AlternateTextureParser.Parse(truncated, false);

        // First entry survives; the truncated tail is dropped rather than throwing.
        var entry = Assert.Single(entries);
        Assert.Equal("BB04:13", entry.ShapeName);
    }

    [Fact]
    public void Parse_CorruptNameLength_DoesNotOverRead()
    {
        // count=1, but nameLen claims 0x7FFFFFFF — must be rejected, not read past the buffer.
        byte[] mods =
        [
            0x01, 0x00, 0x00, 0x00,
            0xFF, 0xFF, 0xFF, 0x7F,
            0x41, 0x42
        ];

        Assert.Empty(AlternateTextureParser.Parse(mods, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TryParseComplete_PreservesStoredFieldsAndOrder(bool bigEndian)
    {
        var mods = BuildMods(bigEndian, ("Second\0", 0x0016A885u, -1), ("First", 0x00ABCDEFu, 3));

        Assert.True(AlternateTextureParser.TryParseComplete(mods, bigEndian, out var entries));
        Assert.Equal(new AlternateTextureEntry[]
        {
            new("Second", 0x0016A885u, -1),
            new("First", 0x00ABCDEFu, 3)
        }, entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TryParseComplete_RejectsEveryTruncatedPrefixWithoutPublishingEntries(bool bigEndian)
    {
        var full = BuildMods(bigEndian, ("First", 0x0016A885u, 0), ("Second", 0x11u, 1));

        for (var length = 0; length < full.Length; length++)
        {
            Assert.False(AlternateTextureParser.TryParseComplete(full.AsSpan(0, length), bigEndian, out var entries));
            Assert.Empty(entries);
        }

        var tolerant = Assert.Single(AlternateTextureParser.Parse(full[..^1], bigEndian));
        Assert.Equal("First", tolerant.ShapeName);
    }

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(false, 1u)]
    [InlineData(false, 3u)]
    [InlineData(false, uint.MaxValue)]
    [InlineData(true, 0u)]
    [InlineData(true, 1u)]
    [InlineData(true, 3u)]
    [InlineData(true, uint.MaxValue)]
    public void TryParseComplete_RejectsCountMismatch(bool bigEndian, uint declaredCount)
    {
        var mods = BuildMods(bigEndian, ("First", 1u, 0), ("Second", 2u, 1));
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(mods, declaredCount);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(mods, declaredCount);
        }

        Assert.False(AlternateTextureParser.TryParseComplete(mods, bigEndian, out var entries));
        Assert.Empty(entries);
        Assert.Equal((int)Math.Min(declaredCount, 2u), AlternateTextureParser.Parse(mods, bigEndian).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TryParseComplete_RejectsTrailingBytesWhileParseKeepsDeclaredEntries(bool bigEndian)
    {
        var mods = BuildMods(bigEndian, ("First", 1u, 0));
        byte[] trailing = [.. mods, 0];

        Assert.False(AlternateTextureParser.TryParseComplete(trailing, bigEndian, out var entries));
        Assert.Empty(entries);
        Assert.Equal("First", Assert.Single(AlternateTextureParser.Parse(trailing, bigEndian)).ShapeName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0")]
    public void TryParseComplete_RejectsEmptyNamesWhileParseKeepsOtherEntries(string emptyName)
    {
        var mods = BuildMods(false, ("First", 1u, 0), (emptyName, 2u, 1), ("Last", 3u, 2));

        Assert.False(AlternateTextureParser.TryParseComplete(mods, false, out var entries));
        Assert.Empty(entries);
        Assert.Equal(new[] { "First", "Last" }, AlternateTextureParser.Parse(mods, false).Select(entry => entry.ShapeName));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void TryParseComplete_RejectsInvalidNameLengths(int nameLength)
    {
        var mods = BuildMods(false, ("First", 1u, 0));
        BinaryPrimitives.WriteInt32LittleEndian(mods.AsSpan(4), nameLength);

        Assert.False(AlternateTextureParser.TryParseComplete(mods, false, out var entries));
        Assert.Empty(entries);
        Assert.Empty(AlternateTextureParser.Parse(mods, false));
    }

    [Fact]
    public void TryParseComplete_RejectsAllBigEndianEntryFields()
    {
        var mods = BuildAllBigEndian(("BB04:13", 0x0016A885u, 1));

        Assert.False(AlternateTextureParser.TryParseComplete(mods, true, out var entries));
        Assert.Empty(entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TryParseComplete_AcceptsOnlyAnExactZeroCountHeader(bool bigEndian)
    {
        var mods = BuildMods(bigEndian);

        Assert.True(AlternateTextureParser.TryParseComplete(mods, bigEndian, out var entries));
        Assert.Empty(entries);
        Assert.False(AlternateTextureParser.TryParseComplete([.. mods, 0], bigEndian, out entries));
        Assert.Empty(entries);
    }
}
