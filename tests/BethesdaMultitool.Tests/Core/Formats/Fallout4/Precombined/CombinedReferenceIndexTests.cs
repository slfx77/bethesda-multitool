using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     XCRI (FO4-PRECOMBINE rule R5; H7, K1): u32 m, u32 n, m mesh keys, then n DWORDS, which from form version 0x72 are
///     (reference, key) pairs and below it references with key 0. The form version is the CELL record header's,
///     Inferred to be the word the engine tests (X9, PF-09).
/// </summary>
public sealed class CombinedReferenceIndexTests
{
    // m = 2 keys [0, 0x8000ABCD], n = 4 dwords: (0x01000A01, 0), (0x01000A02, 0x8000ABCD). 8 + 4 x 2 + 4 x 4 = 32 bytes.
    private static readonly uint[] Words = [2, 4, 0, 0x8000ABCD, 0x01000A01, 0, 0x01000A02, 0x8000ABCD];

    /// <summary>
    ///     Test 7. n counts dwords, not pairs: at form version 131 the 32 bytes hold two pairs. Near miss: the pairs
    ///     reading (n pairs) needs 48 bytes and refuses them.
    /// </summary>
    [Fact]
    public void Xcri_CountsDwordsNotPairs()
    {
        var data = Bytes(Words);
        Assert.Equal(32, data.Length);

        Assert.True(CombinedReferenceIndex.TryParse(data, 131, out var arrays, out var refusal));
        Assert.Null(refusal);
        Assert.Equal(new uint[] { 0, 0x8000ABCD }, arrays.MeshKeys);
        Assert.Equal(new uint[] { 0x01000A01, 0x01000A02 }, arrays.ReferenceFormIds);
        Assert.Equal(new uint[] { 0, 0x8000ABCD }, arrays.ReferenceMeshKeys);
    }

    /// <summary>
    ///     Test 8. Below form version 0x72 each dword is a reference with key 0: the same bytes at 113 give four
    ///     references. The version is the CELL record header's (Inferred, X9). Near miss: at 114 (0x72), two.
    /// </summary>
    [Fact]
    public void Xcri_OldFormVersionHasNoKeys()
    {
        var data = Bytes(Words);

        Assert.True(CombinedReferenceIndex.TryParse(data, 113, out var old, out _));
        Assert.Equal(new uint[] { 0, 0x8000ABCD }, old.MeshKeys);
        Assert.Equal(new uint[] { 0x01000A01, 0, 0x01000A02, 0x8000ABCD }, old.ReferenceFormIds);
        Assert.Equal(new uint[] { 0, 0, 0, 0 }, old.ReferenceMeshKeys);

        Assert.True(CombinedReferenceIndex.TryParse(data, 114, out var paired, out _));
        Assert.Equal(2, paired.ReferenceFormIds.Length);
        Assert.Equal(new uint[] { 0, 0x8000ABCD }, paired.ReferenceMeshKeys);
    }

    /// <summary>
    ///     Test 9. The length must be exactly 8 + 4m + 4n: 36 bytes for m = 2, n = 4 are refused. Near miss: 32 are
    ///     accepted. An odd n from 0x72 and a subrecord shorter than its two counts are refused too.
    /// </summary>
    [Fact]
    public void Xcri_RejectsALengthMismatch()
    {
        var exact = Bytes(Words);
        var longer = Bytes([.. Words, 0x12345678]);
        Assert.Equal(36, longer.Length);

        Assert.False(CombinedReferenceIndex.TryParse(longer, 131, out var none, out var refusal));
        Assert.Null(none);
        Assert.Contains("36", refusal, StringComparison.Ordinal);
        Assert.True(CombinedReferenceIndex.TryParse(exact, 131, out _, out _));

        // m = 0, n = 3: tiles (20 bytes), but three dwords are no whole pairs at 131; at 113 they are three references.
        var odd = Bytes([0, 3, 0x01000A01, 0x01000A02, 0x01000A03]);
        Assert.False(CombinedReferenceIndex.TryParse(odd, 131, out _, out var oddRefusal));
        Assert.Contains("pairs", oddRefusal, StringComparison.Ordinal);
        Assert.True(CombinedReferenceIndex.TryParse(odd, 113, out var oddOld, out _));
        Assert.Equal(3, oddOld.ReferenceFormIds.Length);

        Assert.False(CombinedReferenceIndex.TryParse(new byte[] { 2, 0, 0, 0 }, 131, out _, out _));
    }

    /// <summary>
    ///     BuildLookup maps each listed reference to its key; a reference listed twice keeps its last pair (Inferred); a
    ///     cell without XCRI gives an empty map. Near miss: a first-pair-wins map gives 0x40000001 for 0x01000A01.
    /// </summary>
    [Fact]
    public void Lookup_MapsReferencesToKeysLastPairWins()
    {
        var cell = new CellRecord
        {
            FormId = 0x0000E095,
            CombinedMeshKeys = [0x40000001, 0x40000002],
            CombinedReferenceFormIds = [0x01000A01, 0x01000A02, 0x01000A01],
            CombinedReferenceMeshKeys = [0x40000001, 0x40000002, 0x40000002]
        };

        var lookup = CombinedReferenceIndex.BuildLookup(cell);
        Assert.Equal(2, lookup.Count);
        Assert.Equal(0x40000002u, lookup[0x01000A01]);
        Assert.Equal(0x40000002u, lookup[0x01000A02]);

        Assert.Empty(CombinedReferenceIndex.BuildLookup(new CellRecord { FormId = 0x0000E095 }));

        var mismatched = cell with { CombinedReferenceMeshKeys = [0x40000001] };
        Assert.Throws<ArgumentException>(() => CombinedReferenceIndex.BuildLookup(mismatched));
    }

    private static byte[] Bytes(uint[] words)
    {
        var bytes = new byte[words.Length * 4];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), words[i]);
        }

        return bytes;
    }
}
