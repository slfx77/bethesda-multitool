using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Localization;

/// <summary>
///     Deterministic coverage for the Bethesda string-table parser used to resolve localized
///     plugin text (Skyrim/FO4/Starfield). Builds the wire format by hand so the test needs no
///     game install. Regression: localized FULL names previously decoded to a single garbage
///     character because the 4-byte string ID was read as an inline zstring.
/// </summary>
public class LocalizedStringTablesTests
{
    [Fact]
    public void ParseTable_NullTerminatedStrings_ResolvesById()
    {
        var table = LocalizedStringTables.ParseTable(
            BuildTable(false, (1u, "Skyrim"), (2u, "Whiterun")),
            false);

        Assert.Equal("Skyrim", table[1]);
        Assert.Equal("Whiterun", table[2]);
        Assert.Equal(2, table.Count);
    }

    [Fact]
    public void ParseTable_LengthPrefixedStrings_ResolvesById()
    {
        var table = LocalizedStringTables.ParseTable(
            BuildTable(true, (10u, "A short description."), (11u, "Another one.")),
            true);

        Assert.Equal("A short description.", table[10]);
        Assert.Equal("Another one.", table[11]);
    }

    /// <summary>
    ///     Fallout 76 stores UTF-8 (INFO 003EEAB0's line), Fallout 4's and Skyrim's English tables Windows-1252
    ///     ("Touché!"). Near misses: the first read as Windows-1252, the app's text before 2026-12-16, and the
    ///     second read as UTF-8, which puts a replacement character in it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseTable_Utf8AndWindows1252_AreToldApart(bool lengthPrefixed)
    {
        var table = LocalizedStringTables.ParseTable(
            BuildByteTable(lengthPrefixed, (1u, "Gr\u00fczi!"u8.ToArray()), (2u, [.. "Touch"u8, 0xE9, (byte)'!']),
                (3u, [.. "don"u8, 0x92, (byte)'t']), (4u, "\u30da\u30f3"u8.ToArray())),
            lengthPrefixed);

        Assert.Equal("Gr\u00fczi!", table[1]);
        Assert.NotEqual("Gr\u00c3\u00bczi!", table[1]);
        Assert.Equal("Touch\u00e9!", table[2]);
        Assert.Equal("don\u2019t", table[3]);
        Assert.Equal("\u30da\u30f3", table[4]);
    }

    [Fact]
    public void ParseTable_TruncatedBuffer_ReturnsEmptyWithoutThrowing()
    {
        Assert.Empty(LocalizedStringTables.ParseTable([0x01, 0x02], false));
    }

    /// <summary>
    ///     A .DLSTRINGS or .ILSTRINGS entry whose length word is 0 or 1 is the empty string, as Fallout4.exe's
    ///     StringFileInfo reader hands back its empty global for a length of 1 or less (NG-LSTRINGS R6). Near misses:
    ///     before NG-LSTRINGS a length of 0 dropped the entry (id 1 absent), and a literal one-byte read would show
    ///     "A" for id 3. An entry that runs past the end of the table stays absent.
    /// </summary>
    [Fact]
    public void ParseTable_LengthZeroAndOneEntries_AreEmpty()
    {
        var table = LocalizedStringTables.ParseTable(
            BuildRawTable(
                (1u, 0u, Array.Empty<byte>()),
                (2u, 1u, new byte[] { 0x00 }),
                (3u, 1u, new[] { (byte)'A' }),
                (4u, 4u, new byte[] { (byte)'a', (byte)'b', (byte)'c', 0x00 }),
                (5u, 100u, new[] { (byte)'x' })),
            true);

        Assert.Equal(string.Empty, table[1]);
        Assert.Equal(string.Empty, table[2]);
        Assert.Equal(string.Empty, table[3]);
        Assert.Equal("abc", table[4]);
        Assert.False(table.ContainsKey(5));
        Assert.Equal(4, table.Count);
    }

    /// <summary>
    ///     The Xbox 360 Skyrim master: type <c>4SET</c>, flags big-endian <c>0x00000091</c>, and FULL storing its
    ///     string ID big-endian (WEAP <c>0x00012EB7</c> holds <c>00 00 06 E3</c>, "Iron Sword", in a little-endian
    ///     table). Before 2026-10-14 the plugin was not recognized as localized at all, and had it been, the ID
    ///     would have read as <c>0xE3060000</c>.
    /// </summary>
    [Fact]
    public void TryLoad_BigEndianXbox360Plugin_ResolvesItsBigEndianStringIds()
    {
        byte[] flags = [0x00, 0x00, 0x00, 0x91];
        var dir = NewPluginDirectory("4SET"u8, flags);
        try
        {
            var tables = LocalizedStringTables.TryLoad(Path.Combine(dir, "Test.esm"));

            Assert.NotNull(tables);
            Assert.True(tables.PluginIsBigEndian);
            byte[] stored = [0x00, 0x00, 0x06, 0xE3];
            Assert.Equal(0x6E3u, tables.ReadStringId(stored));

            var context = new RecordParserContext(new EsmRecordScanResult(), localizedStrings: tables);
            Assert.Equal("Iron Sword", context.ReadFullName(stored));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>
    ///     The control: a PC plugin over the same table reads the same four bytes little-endian, misses, and falls
    ///     back to empty text; the byte-swapped ID resolves. Without the byte order the two cases cannot both pass.
    /// </summary>
    [Fact]
    public void TryLoad_LittleEndianPcPlugin_KeepsReadingStringIdsLittleEndian()
    {
        byte[] flags = [0x81, 0x00, 0x00, 0x00];
        var dir = NewPluginDirectory("TES4"u8, flags);
        try
        {
            var tables = LocalizedStringTables.TryLoad(Path.Combine(dir, "Test.esm"));

            Assert.NotNull(tables);
            Assert.False(tables.PluginIsBigEndian);
            var context = new RecordParserContext(new EsmRecordScanResult(), localizedStrings: tables);
            byte[] bigEndianBytes = [0x00, 0x00, 0x06, 0xE3];
            byte[] littleEndianBytes = [0xE3, 0x06, 0x00, 0x00];
            Assert.Equal(string.Empty, context.ReadFullName(bigEndianBytes));
            Assert.Equal("Iron Sword", context.ReadFullName(littleEndianBytes));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void StarfieldMissingOwnerTables_KeepIdsUnresolvedEvenWhenAnotherPluginHasTheId()
    {
        var dir = NewPluginDirectory("TES4"u8, [0x81, 0, 0, 0]);
        try
        {
            var path = Path.Combine(dir, "Missing.esm");
            File.Copy(Path.Combine(dir, "Test.esm"), path);

            var tables = LocalizedStringTables.TryLoad(path, keepEmptyLocalizedTables: true);
            Assert.NotNull(tables);
            var context = new RecordParserContext(new EsmRecordScanResult(), localizedStrings: tables);
            byte[] id = [0xE3, 0x06, 0, 0];
            Assert.Empty(context.ReadFullName(id));
            Assert.Empty(context.ReadDialogueText(id));
            Assert.Empty(context.ReadPromptText(id));

            File.WriteAllBytes(Path.Combine(dir, "Strings", "Missing_en.ILSTRINGS"),
                BuildTable(true, (0x6E3u, "Own response")));
            tables = LocalizedStringTables.TryLoad(path, keepEmptyLocalizedTables: true);
            context = new RecordParserContext(new EsmRecordScanResult(), localizedStrings: tables);
            Assert.Equal("Own response", context.ReadDialogueText(id));
            Assert.Empty(context.ReadPromptText(id));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>
    ///     The localized bit (0x80) is read in the plugin's own byte order. The Fallout 3 and New Vegas Xbox 360
    ///     masters carry big-endian flags <c>0x00000011</c> and stay non-localized; and the flag bytes
    ///     <c>80 00 00 00</c> set the bit only when read little-endian, so they make a <c>TES4</c> plugin localized
    ///     and leave a <c>4SET</c> one inline.
    /// </summary>
    [Fact]
    public void TryLoad_ReadsTheLocalizedFlagInThePluginsByteOrder()
    {
        (byte[] Type, byte[] Flags, bool Localized)[] cases =
        [
            ("4SET"u8.ToArray(), new byte[] { 0x00, 0x00, 0x00, 0x11 }, false),
            ("4SET"u8.ToArray(), new byte[] { 0x80, 0x00, 0x00, 0x00 }, false),
            ("TES4"u8.ToArray(), new byte[] { 0x80, 0x00, 0x00, 0x00 }, true),
            ("TES4"u8.ToArray(), new byte[] { 0x00, 0x00, 0x00, 0x80 }, false)
        ];

        foreach (var (type, flags, localized) in cases)
        {
            var dir = NewPluginDirectory(type, flags);
            try
            {
                var tables = LocalizedStringTables.TryLoad(Path.Combine(dir, "Test.esm"));
                Assert.Equal(localized, tables is not null);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }

    /// <summary>
    ///     A directory holding <c>Test.esm</c> (a 24-byte header: the type, a zero size, the four flag bytes as
    ///     given) and a loose <c>Strings\Test_English.STRINGS</c> mapping 0x6E3 to "Iron Sword".
    /// </summary>
    private static string NewPluginDirectory(ReadOnlySpan<byte> type, byte[] flagBytes)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"lstrings_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(dir, "Strings"));

        var header = new byte[24];
        type.CopyTo(header);
        flagBytes.CopyTo(header, 8);
        File.WriteAllBytes(Path.Combine(dir, "Test.esm"), header);
        File.WriteAllBytes(Path.Combine(dir, "Strings", "Test_English.STRINGS"),
            BuildTable(false, (0x6E3u, "Iron Sword")));
        return dir;
    }

    /// <summary>A length-prefixed table whose entries carry the given length word and bytes, verbatim.</summary>
    private static byte[] BuildRawTable(params (uint Id, uint Length, byte[] Bytes)[] entries)
    {
        var data = new List<byte>();
        var directory = new List<(uint Id, uint Offset)>();
        foreach (var (id, length, bytes) in entries)
        {
            directory.Add((id, (uint)data.Count));
            data.AddRange(BitConverter.GetBytes(length));
            data.AddRange(bytes);
        }

        var result = new List<byte>();
        result.AddRange(BitConverter.GetBytes((uint)entries.Length));
        result.AddRange(BitConverter.GetBytes((uint)data.Count));
        foreach (var (id, offset) in directory)
        {
            result.AddRange(BitConverter.GetBytes(id));
            result.AddRange(BitConverter.GetBytes(offset));
        }

        result.AddRange(data);
        return result.ToArray();
    }

    private static byte[] BuildTable(bool lengthPrefixed, params (uint Id, string Text)[] entries)
    {
        return BuildByteTable(lengthPrefixed,
            [.. entries.Select(entry => (entry.Id, Encoding.ASCII.GetBytes(entry.Text)))]);
    }

    private static byte[] BuildByteTable(bool lengthPrefixed, params (uint Id, byte[] Text)[] entries)
    {
        var data = new List<byte>();
        var directory = new List<(uint Id, uint Offset)>();
        foreach (var (id, bytes) in entries)
        {
            directory.Add((id, (uint)data.Count));
            if (lengthPrefixed)
            {
                data.AddRange(BitConverter.GetBytes((uint)(bytes.Length + 1))); // length includes null
            }

            data.AddRange(bytes);
            data.Add(0);
        }

        var result = new List<byte>();
        result.AddRange(BitConverter.GetBytes((uint)entries.Length)); // count
        result.AddRange(BitConverter.GetBytes((uint)data.Count)); // dataSize
        foreach (var (id, offset) in directory)
        {
            result.AddRange(BitConverter.GetBytes(id));
            result.AddRange(BitConverter.GetBytes(offset));
        }

        result.AddRange(data);
        return result.ToArray();
    }
}