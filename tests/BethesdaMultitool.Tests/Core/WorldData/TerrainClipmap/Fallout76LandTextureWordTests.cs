using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Core.Formats.Esm.Land;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     <see cref="Fallout76LandTextureWord" /> (design r2 6.2; round one's 9.2: "the injector's current decoded weights
///     for the fixture words, pinned"). The decode is held against an independent statement of the rule (the five 3-bit
///     groups reversed, bit 15 dropped), against <c>BtdFile.GetCellLandTexture</c> and against the weights
///     <c>BtdTerrainInjector.BuildTextureLayers</c> builds today on <see cref="SyntheticOddFallout76Btd" /> (decoded
///     word at file sample (x, y): slot 0 = QX &amp; 7, slot 1 = QY &amp; 7, slot 2 = QX &gt;&gt; 3, slot 3 = QY
///     &gt;&gt; 3, QX = x &gt;&gt; 6). Each test names the wrong implementation it catches.
/// </summary>
public class Fallout76LandTextureWordTests
{
    // Decoded 22,415 = 7 | 1 << 3 | 6 << 6 | 3 << 9 | 5 << 12.
    private static readonly int[] PackedWeights = [7, 1, 6, 3, 5];

    // A set: the base slot 5, layer 0 slot 1, layer 1 none, layer 2 slot 2, layers 3 and 4 none.
    private static readonly int[] SetWithAGap = [5, 1, -1, 2, -1, -1, -1, -1];

    // A set: the base slot 0, layers 0 and 1 slots 1 and 2.
    private static readonly int[] SetOfTwoLayers = [0, 1, 2, -1, -1, -1, -1, -1];

    private static readonly float[] GapMix = [2f / 7f, 3f / 7f, 0f, 2f / 7f, 0f, 0f];

    private static readonly float[] SaturatedMix = [0f, 0.5f, 0.5f, 0f, 0f, 0f];

    private static readonly float[] FullLayerMix = [0f, 1f, 0f, 0f, 0f, 0f];

    private static readonly float[] BaseOnlyMix = [1f, 0f, 0f, 0f, 0f, 0f];

    /// <summary>
    ///     Every stored word decodes to its five groups in reverse order with bit 15 dropped (the test's own statement
    ///     of the rule, over all 65,536 words), and the fixture's literal: stored 0x1248 decodes to 0x0249. Near
    ///     misses: the permutation's first step alone (0x1248 gives 0x1049); bit 15 kept (0x8000 gives 0x8000).
    /// </summary>
    [Fact]
    public void Decode_ReversesTheFiveGroupsAndDropsBit15()
    {
        for (var stored = 0; stored <= ushort.MaxValue; stored++)
        {
            Assert.Equal(Reverse((ushort)stored), Fallout76LandTextureWord.Decode((ushort)stored));
        }

        Assert.Equal(0x0249, Fallout76LandTextureWord.Decode(0x1248));
        Assert.Equal(0, Fallout76LandTextureWord.Decode(0x8000));
        Assert.Equal(0x7FFF, Fallout76LandTextureWord.Decode(0xFFFF));
    }

    /// <summary>
    ///     The decode equals the reader's own: cell (1, 0)'s 128 x 128 words from <c>GetCellLandTexture</c> are the
    ///     decode of the stored words <c>ReadLevelWindow</c> returns for the same file samples (704..831, 576..703),
    ///     and equal the fixture's decoded function. Near miss: a decode that differs from the near terrain's (a
    ///     reversal of four groups).
    /// </summary>
    [Fact]
    public void Decode_EqualsTheReadersCellDecode()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var cell = new ushort[128 * 128];
        btd.GetCellLandTexture(cell, 1, 0);
        var heights = new ushort[128 * 128];
        var stored = new ushort[128 * 128];
        btd.ReadLevelWindow(0, 704, 576, 128, 128, heights, stored);
        for (var i = 0; i < cell.Length; i++)
        {
            Assert.Equal(cell[i], Fallout76LandTextureWord.Decode(stored[i]));
            Assert.Equal(SyntheticOddFallout76Btd.LandTextureWord(704 + (i % 128), 576 + (i / 128)), cell[i]);
        }
    }

    /// <summary>
    ///     The injector's layer weights today, pinned: on cell (1, 0) BuildTextureLayers (17 vertices a quadrant edge)
    ///     builds 8 alpha layers (slots 0 and 1 of four quadrants), and every blend entry's opacity is the decode's
    ///     weight / 7 at the alpha pixel it samples (quadrant pixel min(4 q, 63)). The south-west quadrant's slot 0 (QX
    ///     11) is 3 / 7 everywhere and its slot 1 (QY 9) 1 / 7. Near misses: a weight taken from the stored word's
    ///     group (slot 0 of stored (QX 11, QY 9) is group 4's 0); weight / 8.
    /// </summary>
    [Fact]
    public void LayerWeight_IsTheInjectorsWeight()
    {
        using var btd = new BtdFile(SyntheticOddFallout76Btd.Bytes);
        var layers = BtdTerrainInjector.BuildTextureLayers(btd, 1, 0, 17);
        Assert.NotNull(layers);
        var heights = new ushort[128 * 128];
        var stored = new ushort[128 * 128];
        btd.ReadLevelWindow(0, 704, 576, 128, 128, heights, stored);
        var alphas = layers.Where(layer => layer.Kind == LandTextureLayerKind.Alpha).ToList();
        Assert.Equal(8, alphas.Count);
        foreach (var layer in alphas)
        {
            Assert.Equal(289, layer.BlendEntries.Count);
            foreach (var entry in layer.BlendEntries)
            {
                var px = ((layer.Quadrant & 1) * 64) + Math.Min((entry.Position % 17) * 4, 63);
                var py = ((layer.Quadrant >> 1) * 64) + Math.Min((entry.Position / 17) * 4, 63);
                var weight = Fallout76LandTextureWord.LayerWeight(
                    Fallout76LandTextureWord.Decode(stored[(py * 128) + px]), layer.Layer);
                Assert.Equal(weight / 7f, entry.Opacity);
            }
        }

        var southWest = alphas.Where(layer => layer.Quadrant == 0).OrderBy(layer => layer.Layer).ToList();
        Assert.Equal(SyntheticOddFallout76Btd.LandTextureFormId(11), southWest[0].TextureFormId);
        Assert.All(southWest[0].BlendEntries, entry => Assert.Equal(3f / 7f, entry.Opacity));
        Assert.All(southWest[1].BlendEntries, entry => Assert.Equal(1f / 7f, entry.Opacity));
    }

    /// <summary>
    ///     Group k of a decoded word is layer k's weight: 22,415 holds 7, 1, 6, 3, 5. Layers -1 and 5 are refused. Near
    ///     miss: the groups read from the top (5, 3, 6, 1, 7).
    /// </summary>
    [Fact]
    public void LayerWeight_ReadsGroupK()
    {
        var weights = Enumerable.Range(0, 5).Select(layer => Fallout76LandTextureWord.LayerWeight(22_415, layer));
        Assert.Equal(PackedWeights, weights);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fallout76LandTextureWord.LayerWeight(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fallout76LandTextureWord.LayerWeight(0, 5));
    }

    /// <summary>
    ///     The base takes 1 less the layers that have a texture; a layer with no texture adds nothing whatever its
    ///     weight. Decoded weights (3, 6, 2, 0, 0) on the set [5, 1, none, 2, ...]: base 2 / 7, layer 0 3 / 7, layer 1
    ///     0, layer 2 2 / 7. Near miss: the textureless layer's 6 / 7 counted (its weight nonzero, the base 0, all
    ///     renormalized by 11 / 7).
    /// </summary>
    [Fact]
    public void Mix_BaseTakesTheRestAndALayerWithoutATextureAddsNothing()
    {
        var weights = new float[6];
        Fallout76LandTextureWord.Mix(Stored(3, 6, 2, 0, 0), SetWithAGap, weights);
        AssertClose(GapMix, weights);
    }

    /// <summary>
    ///     Weights past 1 are renormalized as the near terrain's table renormalizes a vertex: (7, 7) gives 0.5 and 0.5
    ///     and a base of 0; (7, 0) is exactly 1 (base 0, no rescale); (0, 0) leaves the base 1. Near misses: no
    ///     renormalization (1, 1); a negative base (-1).
    /// </summary>
    [Fact]
    public void Mix_RenormalizesLayersThatSumPastOne()
    {
        var weights = new float[6];
        Fallout76LandTextureWord.Mix(Stored(7, 7, 0, 0, 0), SetOfTwoLayers, weights);
        AssertClose(SaturatedMix, weights);
        Fallout76LandTextureWord.Mix(Stored(7, 0, 0, 0, 0), SetOfTwoLayers, weights);
        AssertClose(FullLayerMix, weights);
        Fallout76LandTextureWord.Mix(Stored(0, 0, 0, 0, 0), SetOfTwoLayers, weights);
        AssertClose(BaseOnlyMix, weights);
    }

    /// <summary>A set or a weight span shorter than 6 is refused. Near miss: an index past the span.</summary>
    [Fact]
    public void Mix_RefusesShortSpans()
    {
        var shortSet = new int[5];
        var set = new int[8];
        var shortWeights = new float[5];
        var weights = new float[6];
        Assert.Throws<ArgumentException>(() => Fallout76LandTextureWord.Mix(0, shortSet, weights));
        Assert.Throws<ArgumentException>(() => Fallout76LandTextureWord.Mix(0, set, shortWeights));
    }

    /// <summary>Each weight within 1e-6 of its expected value.</summary>
    private static void AssertClose(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var slot = 0; slot < expected.Length; slot++)
        {
            Assert.InRange(actual[slot], expected[slot] - 1e-6f, expected[slot] + 1e-6f);
        }
    }

    /// <summary>The test's own statement of the decode: group g of the stored word becomes group 4 - g.</summary>
    private static ushort Reverse(ushort stored)
    {
        var decoded = 0;
        for (var group = 0; group < 5; group++)
        {
            decoded |= ((stored >> (3 * group)) & 7) << (3 * (4 - group));
        }

        return (ushort)decoded;
    }

    /// <summary>The stored word of decoded weights w0..w4 (each group put back in reverse order).</summary>
    private static ushort Stored(int w0, int w1, int w2, int w3, int w4)
    {
        var decoded = w0 | (w1 << 3) | (w2 << 6) | (w3 << 9) | (w4 << 12);
        return Reverse((ushort)decoded);
    }
}
