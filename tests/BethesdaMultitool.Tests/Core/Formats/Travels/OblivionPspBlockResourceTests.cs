using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the Oblivion PSP block container (<see cref="OblivionPspBlockResource" />), written by
///     <see cref="OblivionPspBlockFixtures.Container" /> from the layout of
///     <c>TestOutput/mobile-20261111/PSP-CONV/layout/LAYOUT.md</c> section 1.2 (and the item study's section 1): the
///     measured form read word for word, each refusal at its edge with the near miss beside it, and the notes that are
///     read, never refused.
/// </summary>
public sealed class OblivionPspBlockResourceTests
{
    private const uint ConversationWord = 0x1100;
    private const uint ItemsWord = 0x1101;

    /// <summary>Synthetic pairs, (0, 8) set and (4, 0xFFFFFFFF) null; the stored word 0x00BAAB28 is 4-27 R1's (LAYOUT.md 1.1).</summary>
    private static readonly (uint Field, uint Target)[] MeasuredPairs = [(0, 8), (4, 0xFFFFFFFF)];

    /// <summary>The same pairs in the other order (the studies saw deepest first and header last; the order carries nothing).</summary>
    private static readonly (uint Field, uint Target)[] ReversedPairs = [(4, 0xFFFFFFFF), (0, 8)];

    private static readonly (uint Field, uint Target)[] NoPairs = [];

    /// <summary>Four pairs that sit just inside every edge of an 18-byte block (the near misses of the bad pairs).</summary>
    private static readonly (uint Field, uint Target)[] EdgePairs = [(0, 0xFFFFFFFF), (4, 0), (8, 17), (12, 0xFFFFFFFF)];

    /// <summary>One pair whose field's four bytes end exactly at the end of a 20-byte block.</summary>
    private static readonly (uint Field, uint Target)[] LastWordPair = [(16, 0xFFFFFFFF)];

    private static readonly byte[] ChangedEndMark = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFE];

    private static readonly OblivionPspBlockFixup[] MeasuredFixups =
    [
        new(0, 8, 0x00BAAB28u),
        new(4, null, 0u)
    ];

    private static readonly string[] DisagreeingWordNotes =
    [
        "The fixup at field 0x0 names 0x8 and its stored word is 0; every measured set pair holds the build tool's address.",
        "The null fixup at field 0x4 keeps the stored word 0x00000005; every measured null pair holds 0."
    ];

    private static readonly string[] OtherWordNotes =
    [
        "The word at +0x0C is 0x0; every measured resource holds 0xFFFF.",
        "The word at +0x10 is 2; every measured resource holds 1."
    ];

    /// <summary>The elements of 04 14 00 50 00 that hold 1 (LAYOUT.md 1.6: 4-27 R13 +0x2F0 gives 1, 5, 6, 0xE, 0xF).</summary>
    private static readonly int[] DyingManSetElements = [1, 5, 6, 14, 15];

    private static readonly byte[] DyingManStatus = [0x04, 0x14, 0x00, 0x50, 0x00];

    /// <summary>
    ///     The measured form, 16-byte block, pairs (0, 8) and (4, 0xFFFFFFFF), stored words 0x00BAAB28 and 0: every word
    ///     and pair read back as stored, in stored order, the null target as null, the block a copy. Catches a reader that
    ///     sorts or drops pairs, maps 0xFFFFFFFF to 0 (TryGetFixup(4) would name block offset 0, the type header), or
    ///     loses the stored word.
    /// </summary>
    [Fact]
    public void Read_KeepsTheMeasuredFormWordForWord()
    {
        var block = MeasuredBlock(0x00BAAB28, 0);
        var payload = Container(ConversationWord, block, MeasuredPairs);

        var container = OblivionPspBlockResource.TryRead(payload, out var error);

        Assert.Null(error);
        Assert.NotNull(container);
        Assert.Equal(0x18 + 16 + 4 + 16 + 8, payload.Length);
        Assert.Equal(payload.Length, container.DeclaredLength);
        Assert.Equal(ConversationWord, container.TypeWord);
        Assert.Equal((2u, 0xFFFFu, 1u), (container.Word08, container.Word0C, container.Word10));
        Assert.Equal(16, container.BlockLength);
        Assert.Equal(block, container.Block.ToArray());
        Assert.Equal(MeasuredFixups, container.Fixups);
        Assert.Empty(container.Notes);
        Assert.True(container.TryGetFixup(4, out var nullPair));
        Assert.Null(nullPair.TargetOffset);
        Assert.True(container.TryGetFixup(0, out var setPair));
        Assert.Equal(8, setPair.TargetOffset);
        Assert.False(container.TryGetFixup(8, out _));

        payload[0x18] ^= 0xFF;
        Assert.Equal(block, container.Block.ToArray());
    }

    /// <summary>
    ///     The smallest container (header, empty block, N = 0, end mark) is 36 bytes and reads; one byte less is refused
    ///     by the size check, before L is looked at. Catches an off-by-one minimum.
    /// </summary>
    [Fact]
    public void Read_Refuses35Bytes_Accepts36()
    {
        var smallest = Container(ItemsWord, Array.Empty<byte>(), NoPairs);

        Assert.Equal(36, smallest.Length);
        Assert.NotNull(OblivionPspBlockResource.TryRead(smallest, out var error));
        Assert.Null(error);
        Assert.Null(OblivionPspBlockResource.TryRead(smallest.AsSpan(0, 35), out var shortError));
        Assert.StartsWith("The 35-byte payload is no block resource", shortError, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Under a bound of 64 a 64-byte container reads and a 65-byte one is refused; under 65 it reads. Catches a
    ///     reader with no bound or one off by one. The product's bound is 1 MiB.
    /// </summary>
    [Fact]
    public void Read_RefusesOneByteOverItsBound()
    {
        var fits = Container(ItemsWord, new byte[28], NoPairs);
        var over = Container(ItemsWord, new byte[29], NoPairs);

        Assert.Equal(64, fits.Length);
        Assert.Equal(65, over.Length);
        Assert.NotNull(OblivionPspBlockResource.TryRead(fits, 64, out _));
        Assert.Null(OblivionPspBlockResource.TryRead(over, 64, out var error));
        Assert.StartsWith("The 65-byte payload is no block resource", error, StringComparison.Ordinal);
        Assert.NotNull(OblivionPspBlockResource.TryRead(over, 65, out _));
        Assert.Equal(1_048_576, OblivionPspBlockResource.MaximumPayloadBytes);
    }

    /// <summary>
    ///     L one more than the payload is refused, and so is a payload handed over with its three bytes of 'X' (L three
    ///     less than its length): the product hands over exactly the wrapper's payload length, so there is no pad branch.
    ///     Catches a reader that trusts L, or that strips a pad itself.
    /// </summary>
    [Fact]
    public void Read_RefusesADeclaredLengthOtherThanThePayload()
    {
        var good = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs);
        var longer = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, declaredLengthDelta: 1);
        byte[] padded = [.. good, 0x58, 0x58, 0x58];

        Assert.NotNull(OblivionPspBlockResource.TryRead(good, out _));
        Assert.Null(OblivionPspBlockResource.TryRead(longer, out var longError));
        Assert.Equal("The length L at +0x04 is 69; the payload holds 68 bytes.", longError);
        Assert.Null(OblivionPspBlockResource.TryRead(padded, out var padError));
        Assert.Equal("The length L at +0x04 is 68; the payload holds 71 bytes.", padError);
    }

    /// <summary>
    ///     A word at +0x08 of 3 is read and noted, naming 3 and the measured 2; +0x0C of 0 and +0x10 of 2 give one note
    ///     each, in that order; the measured words give none. Catches a reader that refuses these words (the 2007-1-31
    ///     loader discards them) or ignores them.
    /// </summary>
    [Fact]
    public void Read_NotesUnmeasuredHeaderWords()
    {
        var three = OblivionPspBlockResource.TryRead(
            Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, word08: 3), out var error);
        var others = OblivionPspBlockResource.TryRead(
            Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, word0C: 0, word10: 2), out _);

        Assert.Null(error);
        Assert.NotNull(three);
        Assert.Equal(3u, three.Word08);
        Assert.Equal("The word at +0x08 is 3; every measured resource holds 2.", Assert.Single(three.Notes));
        Assert.NotNull(others);
        Assert.Equal(OtherWordNotes, others.Notes);
    }

    /// <summary>
    ///     N one more and one less than the pairs written are refused with the length they imply; a block length whose
    ///     sum overflows 32 bits is refused before N is read. Catches a reader that trusts N or adds in 32 bits.
    /// </summary>
    [Fact]
    public void Read_RefusesACountThatDoesNotCloseTheLength()
    {
        var more = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, countDelta: 1);
        var fewer = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, countDelta: -1);
        var huge = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs);
        BinaryPrimitives.WriteUInt32LittleEndian(huge.AsSpan(0x14), 0xFFFFFFF0);

        Assert.Null(OblivionPspBlockResource.TryRead(more, out var moreError));
        Assert.Equal("The fixup count N at +0x28 is 3: 0x18 + B + 4 + 8N + 8 is 76, not L = 68.", moreError);
        Assert.Null(OblivionPspBlockResource.TryRead(fewer, out var fewerError));
        Assert.Equal("The fixup count N at +0x28 is 1: 0x18 + B + 4 + 8N + 8 is 60, not L = 68.", fewerError);
        Assert.Null(OblivionPspBlockResource.TryRead(huge, out var hugeError));
        Assert.StartsWith("The block length B at +0x14 is 4294967280:", hugeError, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An end mark whose last byte is 0xFE is refused, naming its place and bytes. Catches a reader without the end
    ///     mark check (its near miss, eight 0xFF, is every other test's container).
    /// </summary>
    [Fact]
    public void Read_RefusesAnEndMarkWithOneByteChanged()
    {
        var payload = Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), MeasuredPairs, endMark: ChangedEndMark);

        Assert.Null(OblivionPspBlockResource.TryRead(payload, out var error));
        Assert.Equal("The 8 bytes before L, at +0x3C, are FF FF FF FF FF FF FF FE, not eight 0xFF.", error);
    }

    /// <summary>
    ///     Each pair refusal alone, on an 18-byte block: a field offset of 2 (not a multiple of 4), of 16 (B - 2: its four
    ///     bytes leave the block), a field stored twice, a target of 18 (B). Their near misses, fields 0, 4, 8 and 12 and
    ///     a target of 17, read (<see cref="Read_AcceptsThePairsBesideTheBadOnes" />).
    /// </summary>
    /// <param name="field">The pair's field offset.</param>
    /// <param name="target">The pair's target.</param>
    /// <param name="twice">Whether the pair is written twice.</param>
    /// <param name="expected">The refusal.</param>
    [Theory]
    [InlineData(2u, 0xFFFFFFFFu, false, "Fixup 0 names the field offset 0x2, which is not a multiple of 4.")]
    [InlineData(16u, 0xFFFFFFFFu, false, "Fixup 0 names the field offset 0x10, whose four bytes leave the 18-byte block.")]
    [InlineData(0u, 0xFFFFFFFFu, true, "Fixup 1 names the field offset 0x0 a second time.")]
    [InlineData(0u, 18u, false,
        "Fixup 0 at field 0x0 names the target 0x12, neither 0xFFFFFFFF nor inside the 18-byte block.")]
    public void Read_RefusesBadPairs(uint field, uint target, bool twice, string expected)
    {
        var pairs = twice ? new[] { (field, target), (field, target) } : new[] { (field, target) };

        Assert.Null(OblivionPspBlockResource.TryRead(Container(ConversationWord, new byte[18], pairs), out var error));
        Assert.Equal(expected, error);
    }

    /// <summary>The near misses of <see cref="Read_RefusesBadPairs" />: the last field inside the block and the last target inside it read.</summary>
    [Fact]
    public void Read_AcceptsThePairsBesideTheBadOnes()
    {
        var container = OblivionPspBlockResource.TryRead(Container(ConversationWord, new byte[18], EdgePairs),
            out var error);

        Assert.Null(error);
        Assert.NotNull(container);
        Assert.Equal(4, container.Fixups.Count);
        Assert.True(container.TryGetFixup(8, out var last));
        Assert.Equal(17, last.TargetOffset);
    }

    /// <summary>
    ///     A pointer field at 16 of a 20-byte block (its four bytes end exactly at B) reads. Catches a field bound written
    ///     with &gt;= instead of &gt; (L = 24 + 20 + 4 + 8 + 8 = 64).
    /// </summary>
    [Fact]
    public void Read_AcceptsAFieldInTheLastFourBytes()
    {
        var container = OblivionPspBlockResource.TryRead(Container(ConversationWord, new byte[20], LastWordPair),
            out var error);

        Assert.Null(error);
        Assert.NotNull(container);
        Assert.True(container.TryGetFixup(16, out _));
    }

    /// <summary>
    ///     A set pair whose stored word is 0 and a null pair whose stored word is 5 are read and noted, the words kept as
    ///     stored. Catches a reader that refuses them (the loader leaves a null pair's stale word in place) or says
    ///     nothing. Near miss: the measured words give no note (<see cref="Read_KeepsTheMeasuredFormWordForWord" />).
    /// </summary>
    [Fact]
    public void Read_NotesAStoredWordThatDisagreesWithItsPair()
    {
        var container = OblivionPspBlockResource.TryRead(
            Container(ConversationWord, MeasuredBlock(0, 5), MeasuredPairs), out var error);

        Assert.Null(error);
        Assert.NotNull(container);
        Assert.Equal(DisagreeingWordNotes, container.Notes);
        Assert.Equal(0u, container.Fixups[0].StoredWord);
        Assert.Equal(5u, container.Fixups[1].StoredWord);
    }

    /// <summary>
    ///     The same pairs stored in the other order give the same pairs by field, and the stored order is kept. Catches a
    ///     reader that depends on the order (the studies saw deepest records first, the type header last).
    /// </summary>
    [Fact]
    public void Read_GivesTheSameFixupsForReversedPairs()
    {
        var reversed = OblivionPspBlockResource.TryRead(
            Container(ConversationWord, MeasuredBlock(0x00BAAB28, 0), ReversedPairs), out var error);

        Assert.Null(error);
        Assert.NotNull(reversed);
        Assert.Equal(4, reversed.Fixups[0].FieldOffset);
        Assert.Equal(MeasuredFixups, reversed.Fixups.OrderBy(static fixup => fixup.FieldOffset));
        Assert.True(reversed.TryGetFixup(0, out var setPair));
        Assert.Equal(8, setPair.TargetOffset);
        Assert.Empty(reversed.Notes);
    }

    /// <summary>
    ///     A fixed text stops at its first 0x00 (what follows, here the remains of a default text, is not text), reads
    ///     every byte as one Latin-1 character, and says when there is no 0x00.
    /// </summary>
    [Fact]
    public void FixedText_StopsAtTheFirstZero_AndSaysWhenThereIsNone()
    {
        byte[] stored = [0x48, 0x55, 0x31, 0x00, 0x20, 0x42, 0x65, 0x65, 0x6E];
        byte[] full = [0x41, 0xE9, 0x43, 0x44];

        Assert.Equal("HU1", OblivionPspFixedText.Read(stored, out var terminated));
        Assert.True(terminated);
        Assert.Equal("A" + (char)0xE9 + "CD", OblivionPspFixedText.Read(full, out var fullTerminated));
        Assert.False(fullTerminated);
    }

    /// <summary>
    ///     Two bits per element, the low bits first: 04 14 00 50 00 gives 1 on elements 1, 5, 6, 14 and 15 and 0 on the
    ///     other 15 of 20; 0x0E gives 2 on element 0 and 3 on element 1; element 20 of 5 bytes throws. Catches the bit
    ///     order reversed within a byte (the set elements would be 2, 5, 6, 12 and 13) and a 4-bit or 1-bit packing.
    /// </summary>
    [Fact]
    public void StatusBits_ReadTwoBitsPerElement_LowBitsFirst()
    {
        var values = Enumerable.Range(0, 20).Select(element => OblivionPspStatusBits.Get(DyingManStatus, element)).ToArray();
        byte[] wide = [0x0E];

        Assert.Equal(DyingManSetElements, Enumerable.Range(0, 20).Where(element => values[element] == 1));
        Assert.All(Enumerable.Range(0, 20).Where(element => !DyingManSetElements.Contains(element)),
            element => Assert.Equal(0, values[element]));
        Assert.Equal(2, OblivionPspStatusBits.Get(wide, 0));
        Assert.Equal(3, OblivionPspStatusBits.Get(wide, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => OblivionPspStatusBits.Get(DyingManStatus, 20));
    }

    /// <summary>A 16-byte block: the two given words at 0 and 4, then eight bytes of a record.</summary>
    private static byte[] MeasuredBlock(uint wordAt0, uint wordAt4)
    {
        var block = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(block, wordAt0);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), wordAt4);
        "GiveItem"u8.CopyTo(block.AsSpan(8));
        return block;
    }
}
