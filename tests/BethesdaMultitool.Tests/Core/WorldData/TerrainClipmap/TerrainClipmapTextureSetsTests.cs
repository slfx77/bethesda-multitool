using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     <see cref="TerrainClipmapTextureSets" /> and <see cref="TerrainClipmapTextureEntries{TEntry}" /> (design r2 3.1
///     and 6.2; round one's 9.2: the quadrant of world x 0 is 201, past-map quadrants are none, near miss the old
///     origin's 200). On <see cref="SyntheticOddFallout76Btd" /> (res 1,152, 18 x 18 quadrants: entry (QX, QY) holds
///     layer slot 0 = QX, slot 1 = QY and the base 19) and <see cref="SyntheticFallout76Btd" /> (16 x 16 cells: 19
///     distinct sets). Each test names the wrong implementation it catches.
/// </summary>
public class TerrainClipmapTextureSetsTests
{
    private static readonly string[] ExpectedDiffuse = ["dA", "default", "dC", "default"];

    private static readonly string?[] ExpectedNormal = [null, "defaultNormal", "nC", "defaultNormal"];

    private static readonly uint[] EntryFormIds = [0xA, 0, 0xC];

    private static readonly int[] AlphaSet = [2, 3, -1, 4, -1, -1, -1, -1];

    private static readonly int[] NorthSet = [1, -1, -1, -1, -1, -1, -1, -1];

    private static readonly int[] SouthSet = [0, -1, -1, -1, -1, -1, -1, -1];

    /// <summary>
    ///     Every one of the 18 x 18 quadrants holds the file's own entry as texture slots: [19, QX, QY, none x 5], so
    ///     324 distinct sets. Quadrants 0 on either axis (file samples 0..63) lie under no cell of -4..4 (cell -5's
    ///     east half) and still hold theirs. Near misses: the map built from the file's cells only (quadrant 0 left
    ///     without a set); slots 0 and 1 swapped (GetCellTextureSet's byte order read forward); the base taken from
    ///     byte 0.
    /// </summary>
    [Fact]
    public void Build_EveryQuadrantHoldsTheFilesEntry()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var sets = TerrainClipmapTextureSets.Build(btd);
        Assert.Equal(18, sets.QuadrantsX);
        Assert.Equal(18, sets.QuadrantsY);
        Assert.Equal(324, sets.SetCount);
        for (var qy = 0; qy < 18; qy++)
        {
            for (var qx = 0; qx < 18; qx++)
            {
                var set = sets.SetAt(qx, qy);
                Assert.NotEqual(TerrainClipmapTextureSets.NoSet, set);
                int[] expected = [19, qx, qy, -1, -1, -1, -1, -1];
                Assert.Equal(expected, sets.Set(set).ToArray());
            }
        }
    }

    /// <summary>
    ///     Equal entry lists share one set. SyntheticFallout76Btd (32 x 32 quadrants) has 19: the south default (base
    ///     0), the north default (base 1), the alpha region's [2, 3, none, 4, none x 4] and sixteen bases 2..17 with no
    ///     layer. Cell (4, -8)'s south-west quadrant (24, 0) is the alpha set; cells (-8, 0) and (7, 7) share the north
    ///     default. Near misses: a set per quadrant (1,024); sets keyed by the raw bytes and the alpha region's layers
    ///     dropped (18).
    /// </summary>
    [Fact]
    public void Build_SharesOneSetPerDistinctEntryList()
    {
        using var btd = new BtdFile(SyntheticFallout76Btd.Bytes);
        var sets = TerrainClipmapTextureSets.Build(btd);
        Assert.Equal(32, sets.QuadrantsX);
        Assert.Equal(19, sets.SetCount);
        Assert.Equal(AlphaSet, sets.Set(sets.SetAt(24, 0)).ToArray());
        Assert.Equal(sets.SetAt(0, 16), sets.SetAt(30, 30));
        Assert.Equal(NorthSet, sets.Set(sets.SetAt(0, 16)).ToArray());
        Assert.Equal(SouthSet, sets.Set(sets.SetAt(0, 0)).ToArray());
    }

    /// <summary>
    ///     A quadrant is 64 file samples from file sample 0, and world 0 is file sample res/2: Appalachia (25,728)
    ///     world 0 is quadrant 201 (12,864 / 64), world -1 quadrant 200, world 2,048 quadrant 202; the 1,152 fixture's
    ///     world 0 is quadrant 9. Near miss: the old cell origin 128 (c - CellMin) (world 0 at sample 12,800: quadrant
    ///     200; the fixture's 8).
    /// </summary>
    [Fact]
    public void QuadrantOfWorld_IsAtTheGamesOrigin()
    {
        Assert.Equal(201, TerrainClipmapTextureSets.QuadrantOfWorld(0, 25_728));
        Assert.Equal(200, TerrainClipmapTextureSets.QuadrantOfWorld(-1, 25_728));
        Assert.Equal(201, TerrainClipmapTextureSets.QuadrantOfWorld(2_047.9, 25_728));
        Assert.Equal(202, TerrainClipmapTextureSets.QuadrantOfWorld(2_048, 25_728));
        Assert.Equal(9, TerrainClipmapTextureSets.QuadrantOfWorld(0, SyntheticOddFallout76Btd.Resolution));
        Assert.Equal(-1, TerrainClipmapTextureSets.QuadrantOfSample(-1));
        Assert.Equal(17, TerrainClipmapTextureSets.QuadrantOfSample(1_151));
    }

    /// <summary>
    ///     A quadrant past the map has no set: quadrants -1 and 18 on either axis, samples -1 and 1,152. Sample (1,151,
    ///     1,151) is the last quadrant's (17, 17). Near misses: an index clamped into the map (quadrant 18 read as 17);
    ///     a negative sample truncated toward zero (sample -1 read as quadrant 0).
    /// </summary>
    [Fact]
    public void PastTheMap_HasNoSet()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var sets = TerrainClipmapTextureSets.Build(btd);
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAt(-1, 0));
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAt(18, 0));
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAt(0, 18));
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAt(0, -1));
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAtSample(1_152, 0));
        Assert.Equal(TerrainClipmapTextureSets.NoSet, sets.SetAtSample(-1, 5));
        Assert.Equal(sets.SetAt(17, 17), sets.SetAtSample(1_151, 1_151));
        Assert.NotEqual(TerrainClipmapTextureSets.NoSet, sets.SetAtSample(0, 0));
    }

    /// <summary>
    ///     The GPU forms hold the same integers: the map's texel qy x 18 + qx is the set of quadrant (qx, qy), the
    ///     table's texel s x 8 + e entry e of set s. Near miss: the map written column-major (texel 1 the set of (0,
    ///     1)).
    /// </summary>
    [Fact]
    public void Texels_AreTheMapAndTheTable()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var sets = TerrainClipmapTextureSets.Build(btd);
        var map = sets.QuadrantMapTexels();
        Assert.Equal(324, map.Length);
        Assert.Equal(sets.SetAt(1, 0), (int)map[1]);
        Assert.Equal(sets.SetAt(5, 7), (int)map[(7 * 18) + 5]);
        var table = sets.TableTexels();
        Assert.Equal(sets.SetCount * TerrainClipmapTextureSets.EntriesPerSet, table.Length);
        var set = sets.SetAt(5, 7);
        Assert.Equal(19f, table[set * 8]);
        Assert.Equal(5f, table[(set * 8) + 1]);
        Assert.Equal(7f, table[(set * 8) + 2]);
        Assert.Equal(-1f, table[(set * 8) + 3]);
    }

    /// <summary>
    ///     Texture slots are the file's table (20 FormIDs, 0x000A0001 + 0x10 i) and one default slot after it, whose
    ///     FormID is the engine-default sentinel 0. Near miss: the default slot missing (19 the last).
    /// </summary>
    [Fact]
    public void Slots_AreTheFilesTableAndTheDefault()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var sets = TerrainClipmapTextureSets.Build(btd);
        Assert.Equal(20, sets.LandTextureFormIds.Count);
        Assert.Equal(20, sets.DefaultTextureSlot);
        Assert.Equal(21, sets.TextureSlotCount);
        Assert.Equal(0x000A_0001u, sets.FormIdOfSlot(0));
        Assert.Equal(0x000A_0131u, sets.FormIdOfSlot(19));
        Assert.Equal(0u, sets.FormIdOfSlot(20));
        Assert.Throws<ArgumentOutOfRangeException>(() => sets.FormIdOfSlot(21));
        Assert.Throws<ArgumentOutOfRangeException>(() => sets.Set(324));
    }

    /// <summary>
    ///     A Starfield-style file (the header-only file of BtdLevelWindowTests) is refused. Near miss: its quadrant map
    ///     read by the Fallout 76 rule.
    /// </summary>
    [Fact]
    public void StarfieldStyleFile_IsRefused()
    {
        var bytes = new byte[44 + 8 + 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), -500f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 1_152);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 1_152);
        using var btd = new BtdFile(bytes);
        Assert.True(btd.IsStarfield);
        Assert.Throws<NotSupportedException>(() => TerrainClipmapTextureSets.Build(btd));
    }

    /// <summary>
    ///     The entries resolve each FormID once, route FormID 0 and the last slot to the defaults (as the near terrain
    ///     routes the sentinel), and report a held entry, diffuse or normal. Near misses: FormID 0 sent to the resolver
    ///     (3 diffuse calls); the default slot missing (3 entries); a null normal handed to the predicate.
    /// </summary>
    [Fact]
    public void Entries_ResolveEachSlotOnceWithTheDefaultLast()
    {
        var diffuseCalls = 0;
        var normalCalls = 0;
        var entries = new TerrainClipmapTextureEntries<string>(EntryFormIds,
            formId =>
            {
                diffuseCalls++;
                return $"d{formId:X}";
            },
            formId =>
            {
                normalCalls++;
                return formId == 0xC ? "nC" : null;
            },
            "default", "defaultNormal");
        Assert.Equal(ExpectedDiffuse, entries.Diffuse);
        Assert.Equal(ExpectedNormal, entries.Normal);
        Assert.Equal(2, diffuseCalls);
        Assert.Equal(2, normalCalls);
        Assert.True(entries.AnyHeld(entry => entry == "dC"));
        Assert.True(entries.AnyHeld(entry => entry == "nC"));
        Assert.False(entries.AnyHeld(entry => entry is null || entry == "x"));
    }
}
