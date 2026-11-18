using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The claims of an Oblivion PSP block resource (<see cref="OblivionPspBlockClaims" />) on one 24-byte block shaped
///     like an item table (the item study's section 2: a type header of a u16 count, two unwritten bytes and an array
///     pointer; one 8-byte record whose first word points at a pool string): the exact tiling is accepted, and each test
///     changes it by one claim, one byte or one pair.
/// </summary>
public sealed class OblivionPspBlockClaimsTests
{
    private const uint RulesWord = 0x1104;

    /// <summary>The header's array pointer at 4 names the record at 8; the record's pointer at 8 names the string at 16.</summary>
    private static readonly (uint Field, uint Target)[] Pairs = [(4, 8), (8, 16)];

    /// <summary>The exact tiling: header, record, string, both pointer fields declared.</summary>
    [Fact]
    public void Close_AcceptsAnExactTiling()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));

        ClaimAll(claims, 8, true);

        Assert.True(claims.TryClose(out var error));
        Assert.Null(error);
    }

    /// <summary>
    ///     The record claimed as 4 bytes leaves 0xC to 0xF unclaimed: refused with the offset, the length and the bytes.
    ///     Near miss: 8 bytes (the exact tiling).
    /// </summary>
    [Fact]
    public void Close_RefusesAGap_NamingOffsetAndBytes()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));

        ClaimAll(claims, 4, true);

        Assert.False(claims.TryClose(out var error));
        Assert.Equal("The block bytes at 0xC (4 bytes: 07 00 00 00) are claimed by no record or string.", error);
    }

    /// <summary>The record claimed as 9 bytes overlaps the string: refused naming both. Near miss: 8 bytes.</summary>
    [Fact]
    public void Close_RefusesAnOverlap()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));

        ClaimAll(claims, 9, true);

        Assert.False(claims.TryClose(out var error));
        Assert.Equal("The record 0 name at 0x10 (8 bytes) overlaps the record 0 at 0x8 (9 bytes).", error);
    }

    /// <summary>
    ///     A second pointer naming the same string start is accepted and gives the same text; a pointer naming the string
    ///     one byte later (its suffix) is an overlap.
    /// </summary>
    [Fact]
    public void Close_AcceptsOneStringClaimedTwice()
    {
        var same = new OblivionPspBlockClaims(Read(Block(0x00)));
        var suffix = new OblivionPspBlockClaims(Read(Block(0x00)));
        ClaimAll(same, 8, true);
        ClaimAll(suffix, 8, true);

        Assert.True(same.TryClaimString(16, "record 1 name", out var again, out _));
        Assert.True(suffix.TryClaimString(17, "record 1 name", out var tail, out _));

        Assert.Equal("ABCDEFG", again);
        Assert.Equal("BCDEFG", tail);
        Assert.True(same.TryClose(out var error));
        Assert.Null(error);
        Assert.False(suffix.TryClose(out var suffixError));
        Assert.Equal("The record 1 name at 0x11 (7 bytes) overlaps the record 0 name at 0x10 (8 bytes).", suffixError);
    }

    /// <summary>The record range claimed a second time is refused at closing. Near miss: claimed once.</summary>
    [Fact]
    public void Close_RefusesARecordClaimedTwice()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));
        ClaimAll(claims, 8, true);

        Assert.True(claims.TryClaim(8, 8, "record 1", out _));

        Assert.False(claims.TryClose(out var error));
        Assert.Equal("The block range 0x8 (8 bytes) is claimed twice: as the record 0 and as the record 1.", error);
    }

    /// <summary>A pointer field the layout declares at 0xC, which no pair names, is refused. Near miss: fields 4 and 8 only.</summary>
    [Fact]
    public void Close_RefusesAPointerFieldWithoutAPair()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));
        ClaimAll(claims, 8, true);

        claims.DeclarePointerField(12);

        Assert.False(claims.TryClose(out var error));
        Assert.Equal("The pointer field at block offset 0xC has no fixup pair.", error);
    }

    /// <summary>
    ///     The pair at field 8 with no pointer field declared there (a layout that reads the record's first word as a
    ///     number) is refused. Near miss: the field declared.
    /// </summary>
    [Fact]
    public void Close_RefusesAPairWithoutAPointerField()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));

        ClaimAll(claims, 8, false);

        Assert.False(claims.TryClose(out var error));
        Assert.Equal("The fixup pair at field 0x8 names no pointer field of the layout.", error);
    }

    /// <summary>The string's last byte 'H' instead of 0x00: the string has no terminator inside the block. Near miss: 0x00.</summary>
    [Fact]
    public void ClaimString_RefusesAStringWithoutTerminator()
    {
        var open = new OblivionPspBlockClaims(Read(Block(0x48)));
        var closed = new OblivionPspBlockClaims(Read(Block(0x00)));

        Assert.False(open.TryClaimString(16, "record 0 name", out var text, out var error));
        Assert.Equal(string.Empty, text);
        Assert.Equal("The record 0 name string at block offset 0x10 has no 0x00 before the block's end.", error);
        Assert.True(closed.TryClaimString(16, "record 0 name", out var closedText, out _));
        Assert.Equal("ABCDEFG", closedText);
    }

    /// <summary>
    ///     A range one byte past the 24-byte block, a negative start and a negative length are refused; the range that
    ///     ends on the block's end, and an empty range there, are claimed. A string at -1 or at 24 (B) is refused by the
    ///     start bound (without it the first throws and the second gives the "no 0x00" text).
    /// </summary>
    [Fact]
    public void Claim_RefusesARangePastTheBlock()
    {
        var claims = new OblivionPspBlockClaims(Read(Block(0x00)));

        Assert.False(claims.TryClaim(16, 9, "record", out var error));
        Assert.Equal("The record at block offset 16 (9 bytes) is not inside the 24-byte block.", error);
        Assert.False(claims.TryClaim(-1, 1, "record", out _));
        Assert.False(claims.TryClaim(0, -1, "record", out _));
        Assert.True(claims.TryClaim(16, 8, "record", out _));
        Assert.True(claims.TryClaim(24, 0, "empty array", out _));
        Assert.False(claims.TryClaimString(-1, "name", out _, out _));
        Assert.False(claims.TryClaimString(24, "name", out _, out var pastError));
        Assert.Equal("The name string at block offset 24 is not inside the 24-byte block.", pastError);
    }

    /// <summary>The claims of the exact tiling, with the record's length and its pointer declaration as given.</summary>
    private static void ClaimAll(OblivionPspBlockClaims claims, int recordLength, bool declareRecordPointer)
    {
        Assert.True(claims.TryClaim(0, 8, "type header", out _));
        Assert.True(claims.TryClaim(8, recordLength, "record 0", out _));
        Assert.True(claims.TryClaimString(16, "record 0 name", out var text, out _));
        Assert.Equal("ABCDEFG", text);
        claims.DeclarePointerField(4);
        if (declareRecordPointer)
        {
            claims.DeclarePointerField(8);
        }
    }

    /// <summary>
    ///     The block: +0 u16 count 1, CD CD; +4 the array pointer (stored address 0x00BF0008); +8 the record's string
    ///     pointer (0x00BF0100); +0xC the record's number 7; +0x10 "ABCDEFG" and <paramref name="lastByte" />.
    /// </summary>
    private static byte[] Block(byte lastByte)
    {
        var block = new byte[24];
        BinaryPrimitives.WriteUInt16LittleEndian(block, 1);
        block[2] = 0xCD;
        block[3] = 0xCD;
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), 0x00BF0008);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(8), 0x00BF0100);
        BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(12), 7);
        "ABCDEFG"u8.CopyTo(block.AsSpan(16));
        block[23] = lastByte;
        return block;
    }

    private static OblivionPspBlockResource Read(byte[] block)
    {
        var container = OblivionPspBlockResource.TryRead(Container(RulesWord, block, Pairs), out var error);
        Assert.Null(error);
        Assert.NotNull(container);
        return container;
    }
}
