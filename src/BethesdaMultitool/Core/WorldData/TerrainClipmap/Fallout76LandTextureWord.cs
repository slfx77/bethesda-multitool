namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The Fallout 76 land-texture word (the LTEX plane of the terrain file, one 16-bit word a sample) and the
///     per-texel texture mix BMT draws from it on the five grids (FO76-CLIPMAP-DRAW design r2 6.2, Ours, D6: "BMT's
///     mix, new; the game's is height-blended, read owed R2"). The CPU twin of the clipmap pixel program's decode: the
///     shader and this class name the same steps, and the tests pin this class against the near terrain's weights.
///     <para>
///         The decode is <c>BtdFile.GetCellLandTexture</c>'s permutation of the stored word (its two steps reverse the
///         order of the five 3-bit groups and drop bit 15). Decoded group k is the weight 0..7 of the quadrant's layer
///         slot k (<c>GetCellTextureSet</c>'s bytes 1 + k), the rule <c>BtdTerrainInjector.BuildTextureLayers</c>
///         reads: a layer at w / 7. <c>BtdFile.ReadLevelWindow</c> returns the STORED word, so the clipmap decodes it
///         here and in the shader, never in the reader.
///     </para>
///     <para>
///         The mix, as <c>CellLayerWeightTable.BuildInto</c> mixes one quadrant's vertex: every layer slot that has a
///         texture adds w / 7; a slot with no texture adds nothing, whatever its weight; the base takes 1 less their
///         sum when that is positive, else nothing; the weights are then renormalized to sum to 1 when they do not
///         already (to within 1e-4, the table's tolerance). It is taken at every texel of the grid's level, so it has
///         none of the table's sums across quadrant and cell edges (design 6.2: texture borders sharper and up to 2
///         texels moved; <c>Fallout76ClipmapMixTests</c> lists the points where the two differ).
///     </para>
/// </summary>
internal static class Fallout76LandTextureWord
{
    /// <summary>The layer slots a word weights (5 x 3 = 15 of its 16 bits).</summary>
    public const int LayerCount = 5;

    /// <summary>Bits per layer weight.</summary>
    public const int BitsPerLayer = 3;

    /// <summary>A layer weight at full opacity.</summary>
    public const int WeightMax = 7;

    /// <summary>The mixed slots: the base (index 0) and the five layers (indices 1 to 5).</summary>
    public const int MixSlots = LayerCount + 1;

    /// <summary><c>CellLayerWeightTable.BuildInto</c>'s renormalization tolerance.</summary>
    private const float RenormalizeTolerance = 1e-4f;

    /// <summary>
    ///     The decoded word of a stored word: <c>BtdFile.GetCellLandTexture</c>'s two steps, unchanged (the five 3-bit
    ///     groups in reverse order, bit 15 dropped).
    /// </summary>
    public static ushort Decode(ushort stored)
    {
        uint word = stored;
        word = ((word & 0x7E00) >> 9) | (word & 0x01C0) | ((word & 0x003F) << 9);
        word = ((word & 0x7038) >> 3) | (word & 0x01C0) | ((word & 0x0E07) << 3);
        return (ushort)word;
    }

    /// <summary>The weight 0..7 of layer slot <paramref name="layer" /> in a DECODED word.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A layer outside 0..4.</exception>
    public static int LayerWeight(ushort decoded, int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerCount);
        return (decoded >> (BitsPerLayer * layer)) & WeightMax;
    }

    /// <summary>
    ///     The mixed weights of one texel: <paramref name="weights" />[0] the base, [1 + k] layer slot k, from the
    ///     STORED word and the quadrant's texture set (<see cref="TerrainClipmapTextureSets.Set" />: entry 0 the base's
    ///     texture slot, entries 1 + k layer k's or <see cref="TerrainClipmapTextureSets.NoTexture" />). The weights
    ///     sum to 1 (in float32, to within the table's tolerance). A texel whose quadrant has no set (past the map) is
    ///     not mixed: the caller draws it in the untextured terrain color (design 6.2, D16).
    /// </summary>
    /// <exception cref="ArgumentException">A set shorter than 6 entries, or a weight span shorter than 6.</exception>
    public static void Mix(ushort stored, ReadOnlySpan<int> setEntries, Span<float> weights)
    {
        if (setEntries.Length < MixSlots)
        {
            throw new ArgumentException($"A texture set holds at least {MixSlots} entries.", nameof(setEntries));
        }

        if (weights.Length < MixSlots)
        {
            throw new ArgumentException($"The mix writes {MixSlots} weights.", nameof(weights));
        }

        var decoded = Decode(stored);
        var layerSum = 0f;
        for (var layer = 0; layer < LayerCount; layer++)
        {
            if (setEntries[1 + layer] == TerrainClipmapTextureSets.NoTexture)
            {
                weights[1 + layer] = 0f;
                continue;
            }

            // The injector's opacity (weight / 7f) in the table's accumulation order (slots ascending).
            var opacity = LayerWeight(decoded, layer) / (float)WeightMax;
            weights[1 + layer] = opacity;
            layerSum += opacity;
        }

        var baseWeight = 1f - layerSum;
        weights[0] = baseWeight > 0f ? baseWeight : 0f;
        var total = layerSum + weights[0];
        if (total > 0f && MathF.Abs(total - 1f) > RenormalizeTolerance)
        {
            var scale = 1f / total;
            for (var slot = 0; slot < MixSlots; slot++)
            {
                weights[slot] *= scale;
            }
        }
    }
}
