using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>The independent 17 by 17 material vertices on each of the four Fallout LAND shapes.</summary>
internal sealed class FalloutLandQuadrantWeights
{
    private const int Edge = LandTextureLayer.VtxtGridEdge;
    private const int Intervals = Edge - 1;
    private const int Vertices = Edge * Edge;
    private const int Slots = 7;
    private readonly int[] _slotCounts = new int[4];
    private readonly uint[] _textures = new uint[4 * Slots];
    private readonly float[] _weights = new float[4 * Vertices * Slots];

    internal static bool Applies(BethesdaGame game, int edge)
        => game is (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) && edge == CellLayerWeightTable.CellVertexCount;

    internal void Build(IReadOnlyList<LandTextureLayer> layers)
    {
        Array.Fill(_slotCounts, 1);
        Array.Clear(_textures);
        Array.Clear(_weights);
        foreach (var layer in layers)
        {
            var quadrant = layer.Quadrant;
            if (quadrant >= 4) continue;
            if (layer.Kind == LandTextureLayerKind.Base)
            {
                _textures[quadrant * Slots] = layer.TextureFormId;
                continue;
            }

            if (layer.Layer >= Slots - 1) continue;
            var slot = layer.Layer + 1;
            _slotCounts[quadrant] = Math.Max(_slotCounts[quadrant], slot + 1);
            _textures[quadrant * Slots + slot] = layer.TextureFormId;
            foreach (var entry in layer.EnumerateVtxt17Entries())
            {
                if (entry.Position < Vertices)
                {
                    var index = (quadrant * Vertices + entry.Position) * Slots + slot;
                    _weights[index] = entry.Opacity > 0f ? entry.Opacity : 0f;
                }
            }
        }

        for (var vertex = 0; vertex < _weights.Length; vertex += Slots)
        {
            var sum = 0f;
            for (var slot = 1; slot < Slots; slot++) sum += _weights[vertex + slot];
            _weights[vertex] = MathF.Max(0f, 1f - sum);
            if (sum <= 1f) continue;
            var scale = 1f / sum;
            for (var slot = 1; slot < Slots; slot++) _weights[vertex + slot] *= scale;
        }
    }

    internal ReadOnlySpan<uint> TextureIds(int quadrant) =>
        _textures.AsSpan(quadrant * Slots, _slotCounts[quadrant]);

    internal ReadOnlySpan<float> VertexWeights(int vertex) => _weights.AsSpan(vertex * Slots, Slots);

    /// <summary>South-origin cell vertex indices from the rasterizer's selected triangle.</summary>
    internal int Accumulate(int i0, int i1, int i2, float b0, float b1, float b2, LayerWeight[] combined)
    {
        const int cellEdge = CellLayerWeightTable.CellVertexCount;
        var x = Math.Min(i0 % cellEdge, Math.Min(i1 % cellEdge, i2 % cellEdge));
        var y = Math.Min(i0 / cellEdge, Math.Min(i1 / cellEdge, i2 / cellEdge));
        var east = x >= Intervals ? 1 : 0;
        var north = y >= Intervals ? 1 : 0;
        var quadrant = 2 * north + east;
        // Convert each south-origin cell index to its quadrant's own 17-wide array, including the shared edges.
        var start = quadrant * Vertices - (north * Edge + east) * Intervals;
        var v0 = (start + i0 / cellEdge * Edge + i0 % cellEdge) * Slots;
        var v1 = (start + i1 / cellEdge * Edge + i1 % cellEdge) * Slots;
        var v2 = (start + i2 / cellEdge * Edge + i2 % cellEdge) * Slots;
        var count = 0;
        for (var slot = 0; slot < Slots; slot++)
        {
            var weight = _weights[v0 + slot] * b0 + _weights[v1 + slot] * b1 + _weights[v2 + slot] * b2;
            if (weight > 0f)
            {
                combined[count++] = new LayerWeight(_textures[quadrant * Slots + slot], weight);
            }
        }

        return count;
    }
}
