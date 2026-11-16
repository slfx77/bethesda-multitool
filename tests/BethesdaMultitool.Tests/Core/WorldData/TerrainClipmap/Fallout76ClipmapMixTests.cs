using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The clipmap's per-texel texture mix against today's near-terrain weights (design r2 6.2:
///     "Fallout76ClipmapMixTests pins the final per-texel weights of a synthetic cell at the 17 x 17 vertex positions
///     against CellLayerWeightTable.Build's weights at the same points; where the two differ ... the test records the
///     differing points"). The clipmap side runs end to end: <see cref="TerrainClipmapLevelData.ReadBand" /> (the
///     stored words), <see cref="TerrainClipmapTextureSets" /> (the quadrant's set) and
///     <see cref="Fallout76LandTextureWord.Mix" />; the near side is <c>BtdTerrainInjector.BuildTextureLayers</c> (17
///     vertices a quadrant edge, Fallout 76's) and <c>CellLayerWeightTable.Build</c> with no neighbor cell. Both are
///     compared per land-texture FormID (the table merges a FormID's entries; the mix keeps them per slot), within
///     1e-6.
///     <para>
///         Table vertex (vx, vy) of the 33 x 33 grid (vy = 0 the cell's NORTH edge) is compared with the texel at file
///         sample (origin + 4 vx, origin + 4 (32 - vy)). RECORDED DIFFERENCES (Inferred in the design, now counted): of
///         the 1,089 points, the 961 off four lines are equal; all 128 on them differ: the two midlines vx = 16 and vy
///         = 16 (the table sums the two or four quadrants that meet there, alpha pixels 63 and 64, and renormalizes;
///         the texel takes its own quadrant only, the east or north one) and the cell's east and north edges vx = 32
///         and vy = 0 (the table clamps onto the cell's own last alpha pixel 127; the texel at sample 128 is the next
///         cell's). The design's other source of difference, the table's cross-cell edge sums, is absent here: no
///         neighbor is passed (the 3D view passes them, so there its west and south edges differ too).
///     </para>
///     <para>
///         <see cref="SyntheticOddFallout76Btd" />: quadrant (QX, QY) holds layer slot 0 = texture QX, slot 1 = texture
///         QY, base 19; its words weight slot 0 by QX &amp; 7, slot 1 by QY &amp; 7, and the textureless slot 2 by QX
///         &gt;&gt; 3 (1 here: a mix that counted it would differ everywhere). Cell (1, 0) (origin (704, 576), QX 11
///         and 12, QY 9 and 10) sums below 1 in every quadrant; cell (3, -1) (origin (960, 448), QX 15 and 16, QY 7 and
///         8) saturates its south-west quadrant (7 / 7 + 7 / 7, renormalized to 0.5 and 0.5).
///     </para>
/// </summary>
public class Fallout76ClipmapMixTests
{
    private const int GridSize = CellLayerWeightTable.CellVertexCount;
    private const int BandSide = 144;
    private const float Tolerance = 1e-6f;

    // Hand walks (Mix_RecordedValues' summary): (texture index, weight).
    private static readonly (int Texture, float Weight)[] SouthWestInside =
        [(11, 3f / 7f), (9, 1f / 7f), (19, 3f / 7f)];

    private static readonly (int Texture, float Weight)[] TableMidline =
        [(11, 3f / 14f), (9, 1f / 7f), (19, 5f / 14f), (12, 2f / 7f)];

    private static readonly (int Texture, float Weight)[] SouthEast = [(12, 4f / 7f), (9, 1f / 7f), (19, 2f / 7f)];

    private static readonly (int Texture, float Weight)[] NextCellSouthWest =
        [(13, 5f / 7f), (9, 1f / 7f), (19, 1f / 7f)];

    private static readonly (int Texture, float Weight)[] Saturated = [(15, 0.5f), (7, 0.5f)];

    /// <summary>
    ///     The 961 points off the four lines agree; the 128 on them all differ. Near misses: a mix that counts a
    ///     textureless slot's weight (no point agrees); a mix without the table's renormalization (cell (3, -1)'s
    ///     south- west quadrant, 289 points, disagrees); the words read by the old cell origin 128 (c - CellMin) (cell
    ///     (1, 0) then reads the words of QX 10 and 11: its interior points differ); the table's vertex rows taken
    ///     south to north.
    /// </summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, -1)]
    public void Mix_EqualsTheNearTerrainsWeightsOffTheMidlinesAndTheNorthAndEastEdges(int cellX, int cellY)
    {
        var (mix, table) = BothSides(cellX, cellY);
        var equal = 0;
        var differ = 0;
        for (var vy = 0; vy < GridSize; vy++)
        {
            for (var vx = 0; vx < GridSize; vx++)
            {
                var onALine = vx is 16 or 32 || vy is 0 or 16;
                var same = Same(mix[vx, vy], table[vx, vy]);
                Assert.True(same != onALine, $"vertex ({vx}, {vy}): same {same}, on a line {onALine}");
                if (same)
                {
                    equal++;
                }
                else
                {
                    differ++;
                }
            }
        }

        Assert.Equal(961, equal);
        Assert.Equal(128, differ);
    }

    /// <summary>
    ///     The recorded values (hand walks of both rules). Cell (1, 0): (8, 24), inside the south-west quadrant, both
    ///     texture 11 at 3 / 7, texture 9 at 1 / 7 and the base 19 at 3 / 7; (16, 24) on the midline, the table half
    ///     the south-west and south-east quadrants (11: 3 / 14, 9: 1 / 7, 19: 5 / 14, 12: 2 / 7), the texel the
    ///     south-east quadrant alone (12: 4 / 7, 9: 1 / 7, 19: 2 / 7); (32, 24) on the east edge, the table the
    ///     south-east quadrant at alpha pixel 127, the texel the next cell's quadrant QX 13 (13: 5 / 7, 9: 1 / 7, 19: 1
    ///     / 7). Cell (3, -1): (8, 24), both renormalized to 15: 0.5 and 7: 0.5. Near misses: no renormalization (15:
    ///     1, 7: 1); the midline texel taken from the west quadrant (11: 3 / 7).
    /// </summary>
    [Fact]
    public void Mix_RecordedValues()
    {
        var (mix, table) = BothSides(1, 0);
        AssertWeights(SouthWestInside, mix[8, 24]);
        AssertWeights(SouthWestInside, table[8, 24]);
        AssertWeights(TableMidline, table[16, 24]);
        AssertWeights(SouthEast, mix[16, 24]);
        AssertWeights(SouthEast, table[32, 24]);
        AssertWeights(NextCellSouthWest, mix[32, 24]);

        var (saturatedMix, saturatedTable) = BothSides(3, -1);
        AssertWeights(Saturated, saturatedMix[8, 24]);
        AssertWeights(Saturated, saturatedTable[8, 24]);
    }

    /// <summary>
    ///     Both sides at every table vertex of a cell, as weight per FormID (zero weights dropped): the clipmap's mix
    ///     at [vx, vy] and the table's.
    /// </summary>
    private static (Dictionary<uint, float>[,] Mix, Dictionary<uint, float>[,] Table) BothSides(int cellX, int cellY)
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var layers = BtdTerrainInjector.BuildTextureLayers(btd, cellX, cellY, 17);
        Assert.NotNull(layers);
        var table = CellLayerWeightTable.Build(layers);
        Assert.NotNull(table);

        var originX = btd.CellOriginSampleX(cellX);
        var originY = btd.CellOriginSampleY(cellY);
        Assert.Equal(SyntheticOddFallout76Btd.Origin(cellX), originX);
        var band = new TerrainClipmapBandData();
        new TerrainClipmapLevelData(0, 1_024, originX, originY).ReadBand(btd, originX, originY, BandSide, BandSide,
            band);
        Assert.Equal(0, band.Read.FailedBlockCount);
        var sets = TerrainClipmapTextureSets.Build(btd);

        var mixSide = new Dictionary<uint, float>[GridSize, GridSize];
        var tableSide = new Dictionary<uint, float>[GridSize, GridSize];
        var weights = new float[Fallout76LandTextureWord.MixSlots];
        for (var vy = 0; vy < GridSize; vy++)
        {
            for (var vx = 0; vx < GridSize; vx++)
            {
                var i = 4 * vx;
                var j = 4 * (32 - vy);
                var set = sets.SetAtSample(originX + i, originY + j);
                Assert.NotEqual(TerrainClipmapTextureSets.NoSet, set);
                var entries = sets.Set(set);
                Fallout76LandTextureWord.Mix(band.LandTextureWords[(j * BandSide) + i], entries, weights);
                var byFormId = new Dictionary<uint, float>();
                for (var slot = 0; slot < Fallout76LandTextureWord.MixSlots; slot++)
                {
                    if (entries[slot] != TerrainClipmapTextureSets.NoTexture && weights[slot] > Tolerance)
                    {
                        var formId = sets.FormIdOfSlot(entries[slot]);
                        byFormId[formId] = byFormId.GetValueOrDefault(formId) + weights[slot];
                    }
                }

                mixSide[vx, vy] = byFormId;
                tableSide[vx, vy] = TableWeights(table.At(vx, vy));
            }
        }

        return (mixSide, tableSide);
    }

    private static Dictionary<uint, float> TableWeights(VertexWeights vertex)
    {
        var byFormId = new Dictionary<uint, float>();
        for (var k = 0; k < vertex.Count; k++)
        {
            var entry = k switch
            {
                0 => vertex.E0,
                1 => vertex.E1,
                2 => vertex.E2,
                3 => vertex.E3,
                _ => vertex.Overflow![k - 4]
            };
            if (entry.Weight > Tolerance)
            {
                byFormId[entry.FormId] = byFormId.GetValueOrDefault(entry.FormId) + entry.Weight;
            }
        }

        return byFormId;
    }

    private static bool Same(Dictionary<uint, float> a, Dictionary<uint, float> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (formId, weight) in a)
        {
            if (!b.TryGetValue(formId, out var other) || MathF.Abs(weight - other) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The weights are exactly these (texture index, weight) pairs, each within 1e-6.</summary>
    private static void AssertWeights((int Texture, float Weight)[] expected, Dictionary<uint, float> actual)
    {
        Assert.Equal(expected.Length, actual.Count);
        foreach (var (texture, weight) in expected)
        {
            Assert.True(actual.TryGetValue(SyntheticOddFallout76Btd.LandTextureFormId(texture), out var value),
                $"texture {texture} missing");
            Assert.InRange(value, weight - Tolerance, weight + Tolerance);
        }
    }
}
