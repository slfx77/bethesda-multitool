namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The per-vertex skin lanes a Fallout 4 BSVertexData stores (cut-2 package K6): four Bone Weights, half floats
///     widened exactly, and four Bone Indices, bytes naming slots of the shape's BSSkin::Instance Bones list, both in
///     stored vertex and lane order. <see cref="NifModelSkinInfluences.FromVertexLanes" /> types them.
/// </summary>
internal sealed class NifVertexSkinLanes
{
    /// <summary>The lanes per vertex.</summary>
    public const int LanesPerVertex = 4;

    /// <summary>Creates the lanes.</summary>
    /// <param name="weights">Four weights per vertex.</param>
    /// <param name="boneIndices">Four palette slots per vertex.</param>
    public NifVertexSkinLanes(float[] weights, byte[] boneIndices)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(boneIndices);
        if (weights.Length != boneIndices.Length || weights.Length % LanesPerVertex != 0)
        {
            throw new ArgumentException("The weights and bone indices must hold four lanes per vertex each.",
                nameof(boneIndices));
        }

        Weights = weights;
        BoneIndices = boneIndices;
    }

    /// <summary>Four weights per vertex, as stored (half floats widened exactly).</summary>
    public IReadOnlyList<float> Weights { get; }

    /// <summary>Four palette slots per vertex, as stored.</summary>
    public IReadOnlyList<byte> BoneIndices { get; }

    /// <summary>The vertex count.</summary>
    public int VertexCount => Weights.Count / LanesPerVertex;
}
