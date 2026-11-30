using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Vectors for <see cref="VanBurenEntityTemplate" />, the whole-record walk of an <c>EEN2</c> template, shaped
///     after the 285 retail records (measured 2026-11-29, VB-OPEN). Each rejection is a near miss that a looser rule
///     passes: the +8 dword off the <c>GENT</c> offset, chunk lengths that leave out their header, bytes after the last
///     chunk, and the two-string reading the lenient <see cref="VanBurenEntityRecord" /> uses. The other walk rules
///     each have a refusal vector: a 48-byte <c>GENT</c>, two of them, a first chunk that is not <c>EEOV</c>, a third
///     string past the record, a record cut inside the five bytes.
/// </summary>
public sealed class VanBurenEntityTemplateTests
{
    private static readonly uint[] WeaponIds = [333, 335, 333, 335];

    private static readonly uint[] NoIds = [0, 0, 0, 0];

    private const string WeaponModel = "GD_WP_9mmAutoloader";
    private const string WeaponTexture = "WP_9mmAutoloader_INV.dds";
    private const string WeaponSecondTexture = "WP_9mmAutoloader_ACT.dds";

    /// <summary>Where the weapon's third string's u16 length sits.</summary>
    private static int ThirdStringAt =>
        VanBurenEntityRecord.HeaderLength + 2 + WeaponModel.Length + 2 + WeaponTexture.Length;

    /// <summary>Where the weapon's three strings end and its five bytes begin.</summary>
    private static int StringsEnd => ThirdStringAt + 2 + WeaponSecondTexture.Length;

    private static byte[] Weapon(
        int stringChunkOffsetDelta = 0,
        bool lengthCountsBodyOnly = false,
        int trailingBytes = 0,
        string lastChunk = "GIWP",
        string firstChunk = "EEOV",
        int stringChunkBodyLength = 32)
    {
        return VanBurenSyntheticInstall.Template(
            WeaponModel,
            WeaponTexture,
            WeaponSecondTexture,
            WeaponIds,
            lastChunk,
            stringChunkOffsetDelta,
            lengthCountsBodyOnly,
            trailingBytes,
            firstChunk,
            stringChunkBodyLength);
    }

    /// <summary>
    ///     The three strings, the chunk walk to the last byte and the four <c>GENT</c> ids of a retail-shaped weapon.
    ///     The weapons are the records whose third string is not empty, so a two-string reader reads its length prefix
    ///     as the five bytes.
    /// </summary>
    [Fact]
    public void TryParse_ReadsTheThreeStringsTheChunksAndTheStringIds()
    {
        var bytes = Weapon();

        Assert.True(VanBurenEntityTemplate.TryParse(bytes, "_WEA/00000.EEN2", out var template, out var error), error);
        Assert.Equal("GD_WP_9mmAutoloader", template.Model);
        Assert.Equal("WP_9mmAutoloader_INV.dds", template.Texture);
        Assert.Equal("WP_9mmAutoloader_ACT.dds", template.SecondTexture);
        Assert.Equal("EEOV GENT GIWP", template.ChunkSequence);
        Assert.Equal(WeaponIds, template.StringIds);
        Assert.Equal(333u, template.NameId);
        Assert.Equal(335u, template.DescriptionId);

        // The chunks tile the record: each starts where the previous ended and the last ends on the final byte.
        var chunks = template.Chunks;
        for (var i = 1; i < chunks.Count; i++)
        {
            Assert.Equal(chunks[i - 1].Offset + chunks[i - 1].Length, chunks[i].Offset);
        }

        Assert.Equal(bytes.Length, chunks[^1].Offset + chunks[^1].Length);
        Assert.Equal(VanBurenEntityTemplate.StringChunkLength, chunks[1].Length);
        Assert.Equal((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)), chunks[1].Offset);
    }

    /// <summary>
    ///     ⚑ The lenient reader stops after TWO strings and SCANS the rest for tags, so the digits and capitals of a
    ///     weapon's third string read as one: the retail .223 Minigun's <c>WP_223Minigun_ACT.dds</c> gives <c>223M</c>,
    ///     one of the false tags a scan reports on three retail weapons. The walk reads the third string as a string,
    ///     so its chunks are exactly the three stored. Near miss: a chunk list built by a scan contains <c>223M</c>.
    /// </summary>
    [Fact]
    public void TheWalkReadsTheThirdStringWhereTheTagScanFindsAFalseTag()
    {
        var bytes = VanBurenSyntheticInstall.Template(
            "GD_WP_223Minigun",
            "WP_223Minigun_INV.dds",
            "WP_223Minigun_ACT.dds",
            WeaponIds,
            "GIWP");

        var scanned = VanBurenEntityRecord.Parse(bytes, "_WEA/00001.EEN2");
        var walked = VanBurenEntityTemplate.Parse(bytes, "_WEA/00001.EEN2");

        Assert.Contains("223M", scanned.NestedTags);
        Assert.Equal("EEOV GENT GIWP", walked.ChunkSequence);
        Assert.Equal("WP_223Minigun_ACT.dds", walked.SecondTexture);
        Assert.Equal((uint)walked.Chunks[1].Offset, scanned.Unknown);
    }

    /// <summary>The dword at +8 IS the <c>GENT</c> offset (285 of 285 retail): one byte off is refused.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TryParse_RefusesAPlusEightDwordThatMissesTheStringChunk(int delta)
    {
        var bytes = Weapon(stringChunkOffsetDelta: delta);

        Assert.False(VanBurenEntityTemplate.TryParse(bytes, "bad", out _, out var error));
        Assert.Contains("+8", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A chunk's length counts its 12-byte header: a length of the body alone puts the next tag 12 bytes early,
    ///     inside the chunk, and the walk refuses it rather than resynchronizing.
    /// </summary>
    [Fact]
    public void TryParse_RefusesChunkLengthsThatLeaveOutTheirHeader()
    {
        Assert.False(VanBurenEntityTemplate.TryParse(Weapon(lengthCountsBodyOnly: true), "bad", out _, out _));
    }

    /// <summary>
    ///     The walk must end on the last byte: twelve zero bytes after the last chunk are no chunk, nor are three.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void TryParse_RefusesBytesAfterTheLastChunk(int trailing)
    {
        Assert.False(VanBurenEntityTemplate.TryParse(Weapon(trailingBytes: trailing), "bad", out _, out _));
    }

    /// <summary>
    ///     A record that is not <c>EEN2</c>, or whose +4 dword is not zero, is refused before the strings.
    /// </summary>
    [Fact]
    public void TryParse_RefusesAnotherTagAndANonZeroDwordAtFour()
    {
        var other = Weapon();
        "EEN3"u8.CopyTo(other);
        var nonZero = Weapon();
        BinaryPrimitives.WriteUInt32LittleEndian(nonZero.AsSpan(4), 1);

        Assert.False(VanBurenEntityTemplate.TryParse(other, "bad", out _, out _));
        Assert.False(VanBurenEntityTemplate.TryParse(nonZero, "bad", out _, out _));
        Assert.Throws<InvalidDataException>(() => VanBurenEntityTemplate.Parse(nonZero, "bad"));
    }

    /// <summary>
    ///     A template with no strings and no name id: empty strings are fields of zero length, and an id of 0 stays 0
    ///     (178 of the 285 retail templates carry no name).
    /// </summary>
    [Fact]
    public void TryParse_KeepsEmptyStringsAndZeroIds()
    {
        var bytes = VanBurenSyntheticInstall.Template(string.Empty, string.Empty, string.Empty, NoIds, "GCRE");

        var template = VanBurenEntityTemplate.Parse(bytes, "_CRT/00054.EEN2");

        Assert.Equal(string.Empty, template.Model);
        Assert.Equal(string.Empty, template.Texture);
        Assert.Equal(0u, template.NameId);
        Assert.Equal("EEOV GENT GCRE", template.ChunkSequence);
    }

    /// <summary>
    ///     A <c>GENT</c> of 48 bytes walks and its +8 is right, so only the size rule refuses it (44 on all 285 retail
    ///     records). Near miss: a reader that took any <c>GENT</c> would read its ids and four more bytes as data.
    /// </summary>
    [Fact]
    public void TryParse_RefusesAStringChunkThatIsNot44Bytes()
    {
        var bytes = Weapon(stringChunkBodyLength: 36);
        var declared = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        Assert.True(bytes.AsSpan(declared, 4).SequenceEqual("GENT"u8));

        Assert.False(VanBurenEntityTemplate.TryParse(bytes, "bad", out _, out var error));
        Assert.Contains("is 48 bytes", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Two <c>GENT</c> chunks are refused (every retail record holds one) rather than either being read.
    /// </summary>
    [Fact]
    public void TryParse_RefusesTwoStringChunks()
    {
        Assert.False(VanBurenEntityTemplate.TryParse(Weapon(lastChunk: "GENT"), "bad", out _, out var error));
        Assert.Contains("2 GENT chunks", error, StringComparison.Ordinal);
    }

    /// <summary>A record whose first chunk is <c>GITM</c>, not <c>EEOV</c> (285 of 285 retail), is refused.</summary>
    [Fact]
    public void TryParse_RefusesAFirstChunkThatIsNotEeov()
    {
        Assert.False(VanBurenEntityTemplate.TryParse(Weapon(firstChunk: "GITM"), "bad", out _, out var error));
        Assert.Contains("first chunk", error, StringComparison.Ordinal);
    }

    /// <summary>A third string declaring 0xFFFF bytes runs past the record and is refused, never truncated.</summary>
    [Fact]
    public void TryParse_RefusesAThirdStringThatRunsPastTheRecord()
    {
        var bytes = Weapon();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ThirdStringAt), 0xFFFF);

        Assert.False(VanBurenEntityTemplate.TryParse(bytes, "bad", out _, out var error));
        Assert.Contains("three length-prefixed strings", error, StringComparison.Ordinal);
    }

    /// <summary>A record cut two bytes after its strings ends inside the five bytes and is refused.</summary>
    [Fact]
    public void TryParse_RefusesARecordCutInsideTheFiveBytes()
    {
        var bytes = Weapon()[..(StringsEnd + 2)];

        Assert.False(VanBurenEntityTemplate.TryParse(bytes, "bad", out _, out var error));
        Assert.Contains("inside the 5 bytes", error, StringComparison.Ordinal);
    }
}
