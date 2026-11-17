using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The strict reader of one Oblivion PSP string database, on members written by <see cref="OblivionPspStringFixtures" />.
///     Each refusal case breaks one rule of the layout; each control sits on the other side of the same rule.
/// </summary>
public sealed class OblivionPspStringDatabaseTests : IDisposable
{
    private const string Member = "English__United_States_.sdb";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-sdb-{Guid.NewGuid():N}");

    public OblivionPspStringDatabaseTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     An offset counts UTF-16 units: offset 2 is "BC" as units (as bytes it is unit 1, the ending unit of "A"). A
    ///     reader that takes offsets as bytes refuses this valid member.
    /// </summary>
    [Fact]
    public void Offsets_AreUnits()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Sdb(2, [(1, 0), (2, 2)], OblivionPspStringFixtures.Heap("A", "BC")), Member);

        Assert.Equal("A", database.Entries[0].Text);
        Assert.Equal("BC", database.Entries[1].Text);
        Assert.Equal(2, database.Entries[1].Offset);
        Assert.Equal(5, database.HeapUnits);
        Assert.Equal(2, database.HeapStrings);
    }

    /// <summary>
    ///     The reverse: offset 4 is the start of "BC" as BYTES but the ending unit of "BC" as units, so a byte reader
    ///     accepts this member and the unit reader refuses it (R8), naming the string it lands in.
    /// </summary>
    [Fact]
    public void AnOffsetThatIsValidOnlyAsBytes_IsRefused()
    {
        var bytes = OblivionPspStringFixtures.Sdb(2, [(1, 0), (2, 4)], OblivionPspStringFixtures.Heap("A", "BC"));

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.Equal(
            "'English__United_States_.sdb' is not an Oblivion PSP string database: key 0x00000002 names unit 4, " +
            "inside the string that starts at unit 2. Offsets count UTF-16 units, not bytes.", refused.Message);
    }

    /// <summary>
    ///     R2 on the whole word: 1 and 3 differ in the low byte, 0x00010002 and 0x02000002 only in the upper bytes, so a
    ///     reader that tests the low byte or the low 16 bits passes them and fails here.
    /// </summary>
    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(0x00010002u)]
    [InlineData(0x02000002u)]
    public void AnotherVersion_IsRefused(uint version)
    {
        var bytes = OblivionPspStringFixtures.Sdb(version, [(1, 0)], OblivionPspStringFixtures.Heap("A"));

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.Contains($"its version is {version}; only version 2 is known", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     R3: a count one pair short, and 0xFFFFFFFF keys on 16 bytes. A reader with 32-bit size arithmetic wraps the
    ///     second (8 + 8 x 0xFFFFFFFF overflows) and fails with an index error or an allocation, not this refusal.
    /// </summary>
    [Theory]
    [InlineData(2u, "it declares 2 keys, which need 24 bytes; the member is 16.")]
    [InlineData(0xFFFFFFFFu, "it declares 4294967295 keys, which need 34359738368 bytes; the member is 16.")]
    public void ACountThatDoesNotFit_IsRefused(uint count, string reason)
    {
        var bytes = WithCount(OblivionPspStringFixtures.Sdb(2, [(1, 0)], Array.Empty<byte>()), count);

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith(reason, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A key that occurs twice refuses the member and names both entries (a reader keeping the last wins fails).</summary>
    [Fact]
    public void AKeyTwice_IsRefused()
    {
        var bytes = OblivionPspStringFixtures.Sdb(2, [(5, 0), (5, 0)], OblivionPspStringFixtures.Heap("A"));

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith("key 0x00000005 occurs twice (entries 0 and 1).", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Key order is a reported property, never a refusal: falling keys in a .sdb parse as Stored with one descent. A
    ///     reader that refuses keys that are not ascending (the first design's rule) fails.
    /// </summary>
    [Fact]
    public void FallingKeys_AreRead_AndReportedAsStoredOrder()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Database((7, "seven"), (5, "five")), Member);

        Assert.Equal(OblivionPspKeyOrder.Stored, database.KeyOrder);
        Assert.Equal(1, database.KeyDescents);
        Assert.Equal(7u, database.Entries[0].Key);
        Assert.Equal("five", database.Find(5)?.Text);
    }

    /// <summary>
    ///     A key above 0x7FFFFFFF in a .sdb is read and counted. A reader that compares keys as signed numbers calls
    ///     0x80000000 a descent after 0x7FFFFFFF; one that refuses such keys fails.
    /// </summary>
    [Fact]
    public void AKeyAboveTheMask_IsRead_AndCounted()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Database((0x7FFFFFFF, "low"), (0x80000000, "high")), Member);

        Assert.Equal(OblivionPspKeyOrder.Ascending, database.KeyOrder);
        Assert.Equal(1, database.KeysAboveMask);
        Assert.Equal(0x80000000u, database.Entries[1].Key);
    }

    /// <summary>
    ///     R7 at the heap's end and at 0xFFFFFFFF, printed unsigned. A reader that narrows the offset to a signed int first
    ///     sees -1, passes the bound check and fails with an index error instead.
    /// </summary>
    [Theory]
    [InlineData(5u, "key 0x00000002 names unit 5; the heap holds 5 units.")]
    [InlineData(0xFFFFFFFFu, "key 0x00000002 names unit 4294967295; the heap holds 5 units.")]
    public void AnOffsetPastTheHeap_IsRefused(uint offset, string reason)
    {
        var bytes = OblivionPspStringFixtures.Sdb(2, [(1, 0), (2, offset)], OblivionPspStringFixtures.Heap("A", "BC"));

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith(reason, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>R6: the heap's last string has no ending unit (a reader that takes the heap's end as one accepts it).</summary>
    [Fact]
    public void AnUnterminatedLastString_IsRefused()
    {
        byte[] heap = [.. OblivionPspStringFixtures.Heap("A"), 0x42, 0x00];
        var bytes = OblivionPspStringFixtures.Sdb(2, [(1, 0)], heap);

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith("the heap's last string, at unit 2, has no ending 0x0000 unit.", refused.Message,
            StringComparison.Ordinal);
    }

    /// <summary>R4: an odd heap (a reader that floors the length to whole units accepts it).</summary>
    [Fact]
    public void AnOddHeap_IsRefused()
    {
        byte[] heap = [.. OblivionPspStringFixtures.Heap("A"), 0x42];
        var bytes = OblivionPspStringFixtures.Sdb(2, [(1, 0)], heap);

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith("its text heap is 5 bytes, an odd number: UTF-16 units cannot tile it.", refused.Message,
            StringComparison.Ordinal);
    }

    /// <summary>R1: 0 and 7 bytes (a reader without a minimum length fails with an index error).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void AMemberShorterThanItsHeader_IsRefused(int length)
    {
        var refused = Assert.Throws<InvalidDataException>(() =>
            OblivionPspStringDatabase.Parse(new byte[length], Member));

        Assert.EndsWith($"it is {length} bytes, shorter than its 8-byte header.", refused.Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     R0 is checked first: a member one byte over 4 MiB is refused by its size, not by its version (it is all
    ///     zeros). A reader that checks the version first gives R2.
    /// </summary>
    [Fact]
    public void AMemberOverTheBound_IsRefusedBySize()
    {
        var bytes = new byte[OblivionPspStringDatabase.MaximumMemberBytes + 1];

        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(bytes, Member));

        Assert.EndsWith("it is 4194305 bytes; the largest retail database is 169,096 bytes and the reader stops at 4 MiB.",
            refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ReadFile holds its bound: with a 64-byte bound a 64-byte member is read and a 66-byte one refused with R0's
    ///     text. An off-by-one at the bound, or a ReadFile that ignores its bound, fails one of the two. That the length
    ///     is checked BEFORE the read is not shown: a check after the read gives the same refusal.
    /// </summary>
    [Fact]
    public void ReadFile_ChecksTheBoundOnTheFile()
    {
        var fits = Path.Combine(_root, "fits.sdb");
        var over = Path.Combine(_root, "over.sdb");
        File.WriteAllBytes(fits, OblivionPspStringFixtures.Database((1, new string('a', 23))));
        File.WriteAllBytes(over, OblivionPspStringFixtures.Database((1, new string('a', 24))));
        Assert.Equal(64, new FileInfo(fits).Length);
        Assert.Equal(66, new FileInfo(over).Length);

        var read = OblivionPspStringDatabase.ReadFile(fits, 64);
        var refused = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.ReadFile(over, 64));

        Assert.Equal(23, read.Entries[0].Text.Length);
        Assert.Equal(
            "'over.sdb' is not an Oblivion PSP string database: it is 66 bytes; the largest retail database is 169,096 " +
            "bytes and the reader stops at 4 MiB.", refused.Message);
    }

    /// <summary>A loose file whose name is neither a .sdb nor String.db has no key rule and is refused before it is read.</summary>
    [Fact]
    public void ReadFile_AnotherName_IsAnArgumentError()
    {
        var path = Path.Combine(_root, "strings.txt");
        File.WriteAllBytes(path, OblivionPspStringFixtures.Database((1, "a")));

        Assert.Throws<ArgumentException>(() => OblivionPspStringDatabase.ReadFile(path));
    }

    /// <summary>
    ///     Every stored unit is kept: a trailing 0x0D, U+2019, U+00A0, U+00A3, a 0x0A, and U+0100 between two Latin
    ///     letters (bytes 41 00 00 01 42 00, whose middle zero bytes a terminator search over BYTES would end the string
    ///     at). Catches Trim, ASCII or Latin-1 decoding and a byte-wise terminator search.
    /// </summary>
    [Fact]
    public void Texts_KeepEveryStoredUnit()
    {
        string[] texts =
        [
            "Argonian description\r",
            "I don" + (char)0x2019 + "t know",
            "mind?" + (char)0xA0 + "Only",
            "!\"" + (char)0xA3 + "$%",
            "A" + (char)0x100 + "B",
            "a\nb"
        ];
        var rows = texts.Select(static (text, index) => ((uint)(index + 1), text)).ToArray();

        var database = OblivionPspStringDatabase.Parse(OblivionPspStringFixtures.Database(rows), Member);

        Assert.Equal(texts, database.Entries.Select(static entry => entry.Text));
        Assert.Equal(1, database.CarriageReturns);
        Assert.Equal(1, database.LineFeeds);
        Assert.Equal(0, database.ControlUnits);
    }

    /// <summary>
    ///     Three keys of one text share one offset, one string instance and a count of 3; two keys of the empty string at
    ///     offset 0 share a count of 2. Catches KeysAtOffset fixed at 1 and a string built per key.
    /// </summary>
    [Fact]
    public void SharedOffsets_ShareOneString()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Database((1, ""), (2, ""), (3, "same"), (4, "same"), (5, "same")), Member);

        Assert.Equal(0, database.Entries[0].Offset);
        Assert.Equal(2, database.Entries[0].KeysAtOffset);
        Assert.Equal(2, database.Entries[1].KeysAtOffset);
        Assert.Equal(1, database.Entries[2].Offset);
        Assert.All(database.Entries.Skip(2), static entry => Assert.Equal(3, entry.KeysAtOffset));
        Assert.Same(database.Entries[2].Text, database.Entries[3].Text);
        Assert.Same(database.Entries[2].Text, database.Entries[4].Text);
        Assert.Equal(2, database.HeapStrings);
    }

    /// <summary>
    ///     Oddities are counted and the member is read: a string no key names, a 0x01 unit and a lone 0xD800, kept as
    ///     that unit; a valid surrogate pair is kept and not counted as lone. Catches a reader that refuses them, a
    ///     decoder that replaces the lone surrogate by U+FFFD, and a counter that calls each unit of a pair lone.
    /// </summary>
    [Fact]
    public void Oddities_AreCounted_AndTheMemberIsRead()
    {
        var lone = (char)0xD800 + "x";
        var pair = string.Empty + (char)0xD83D + (char)0xDE00;
        var heap = OblivionPspStringFixtures.Heap("a" + (char)1, lone, "nobody", pair);
        var bytes = OblivionPspStringFixtures.Sdb(2, [(1, 0), (2, 3), (3, 13)], heap);

        var database = OblivionPspStringDatabase.Parse(bytes, Member);

        Assert.Equal(1, database.UnreferencedStrings);
        Assert.Equal(1, database.ControlUnits);
        Assert.Equal(1, database.LoneSurrogates);
        Assert.Equal((char)0xD800, database.Entries[1].Text[0]);
        Assert.Equal(pair, database.Entries[2].Text);
        Assert.Equal(4, database.HeapStrings);
    }

    /// <summary>
    ///     Find at both ends, a miss, and on a table in stored order (a binary search over the table would miss there).
    /// </summary>
    [Fact]
    public void Find_UsesTheKeyNotThePosition()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Database((9, "nine"), (2, "two"), (5, "five")), Member);

        Assert.Equal("nine", database.Find(9)?.Text);
        Assert.Equal("five", database.Find(5)?.Text);
        Assert.Equal("two", database.Find(2)?.Text);
        Assert.Null(database.Find(3));
    }

    /// <summary>
    ///     Escape gives one line: backslash, CR, LF and other units below 0x20 (0x01, and the tab June's texts hold)
    ///     escaped, everything else as stored. A
    ///     display that prints the stored text breaks the line; one that escapes only CR and LF is ambiguous with a
    ///     stored backslash.
    /// </summary>
    [Fact]
    public void Escape_GivesOneLine()
    {
        var text = "a" + @"\" + "b\rc\nd" + (char)1 + "\t" + (char)0xA3;

        var escaped = OblivionPspStringDatabase.Escape(text);

        Assert.Equal("a" + @"\\" + "b" + @"\r" + "c" + @"\n" + "d" + @"\" + "u0001" + @"\" + "u0009" + (char)0xA3,
            escaped);
        Assert.Same("plain", OblivionPspStringDatabase.Escape("plain"));
    }

    /// <summary>
    ///     A member with no key and no heap parses; one pair with no heap is R7 ("names unit 0; the heap holds 0 units"),
    ///     not R3: the two are the controls of R1 and R3.
    /// </summary>
    [Fact]
    public void AnEmptyTable_Parses_AndOnePairWithoutAHeap_IsR7()
    {
        var empty = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Sdb(2, Array.Empty<(uint Key, uint Offset)>(), Array.Empty<byte>()), Member);
        var refused = Assert.Throws<InvalidDataException>(() =>
            OblivionPspStringDatabase.Parse(OblivionPspStringFixtures.Sdb(2, [(1, 0)], Array.Empty<byte>()), Member));

        Assert.Empty(empty.Entries);
        Assert.Equal(0, empty.HeapUnits);
        Assert.EndsWith("key 0x00000001 names unit 0; the heap holds 0 units.", refused.Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     R9: 65,537 keys in a member long enough for them are refused by the key bound; 65,536 zero pairs pass the bound
    ///     and stop at the duplicate key instead (R5), so the bound sits exactly at 65,536.
    /// </summary>
    [Fact]
    public void MoreKeysThanTheBound_AreRefused()
    {
        var over = WithCount(new byte[8 + (8 * 65_537)], 65_537);
        var atBound = WithCount(new byte[8 + (8 * 65_536)], 65_536);

        var refusedOver = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(over, Member));
        var refusedAt = Assert.Throws<InvalidDataException>(() => OblivionPspStringDatabase.Parse(atBound, Member));

        Assert.EndsWith(
            "it declares 65537 keys; the largest retail database has 1,894 and the reader stops at 65,536.",
            refusedOver.Message, StringComparison.Ordinal);
        Assert.EndsWith("key 0x00000000 occurs twice (entries 0 and 1).", refusedAt.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The June form: String.db takes the exclusive-or rule from its name, keeps its stored order (two descents) and
    ///     its full 32-bit keys (two above 0x7FFFFFFF; the keys are j1-j3.txt lines 6 to 9's). A reader that masks the
    ///     keys loses F3A72074 and B1C3F467; one that refuses unsorted keys refuses the member.
    /// </summary>
    [Fact]
    public void TheJuneForm_IsRead()
    {
        var bytes = OblivionPspStringFixtures.Database((0xF3A72074, "MAIN MENU"), (0x09B4BFEB, "WAITING"),
            (0xB1C3F467, "Back"), (0x6CEC470D, "PAUSE MENU"));

        var database = OblivionPspStringDatabase.Parse(bytes, OblivionPspKeyHash.JuneMemberName);

        Assert.Equal(OblivionPspKeyRule.XorFold32, database.Rule);
        Assert.Equal(OblivionPspKeyOrder.Stored, database.KeyOrder);
        Assert.Equal(2, database.KeyDescents);
        Assert.Equal(2, database.KeysAboveMask);
        Assert.Equal(0xF3A72074u, database.Entries[0].Key);
        Assert.Equal("MAIN MENU", database.Find(0xF3A72074)?.Text);
        Assert.Throws<ArgumentException>(() => OblivionPspStringDatabase.Parse(bytes, "Strings.db"));
    }

    private static byte[] WithCount(byte[] member, uint count)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(member.AsSpan(0, 4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(member.AsSpan(4, 4), count);
        return member;
    }
}
