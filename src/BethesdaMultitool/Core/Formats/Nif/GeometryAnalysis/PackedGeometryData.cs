namespace BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

/// <summary>
///     Geometry data extracted from BSPackedAdditionalGeometryData.
/// </summary>
internal sealed class PackedGeometryData
{
    internal bool IsSkyrimXboxPacked { get; init; }
    internal bool IsSkyrimXboxPackedSkin { get; init; }
    internal string? OmittedAttributes { get; set; }

    public ushort NumVertices { get; set; }
    public float[]? Positions { get; set; }
    public float[]? Normals { get; set; }

    /// <summary>
    ///     The PC NiGeometryData "Tangents" array (written first), three floats per vertex: the HIGHER-offset packed frame
    ///     stream, which runs along +dP/dv in retail files.
    /// </summary>
    public float[]? Tangents { get; set; }

    /// <summary>
    ///     The PC NiGeometryData "Bitangents" array (written second), three floats per vertex: the LOWER-offset packed
    ///     frame stream, which runs along +dP/du in retail files (NifPackedDataExtractor.AssignUnitLengthStreams).
    /// </summary>
    public float[]? Bitangents { get; set; }

    public float[]? UVs { get; set; }

    /// <summary>Vertex colors as RGBA bytes (4 bytes per vertex).</summary>
    public byte[]? VertexColors { get; set; }

    /// <summary>
    ///     Bone indices for skinned meshes (4 bytes per vertex).
    ///     Each vertex references up to 4 bones by index.
    ///     These are global indices into NiSkinInstance.BoneRefs[].
    /// </summary>
    public byte[]? BoneIndices { get; set; }

    /// <summary>
    ///     Bone weights for skinned meshes (4 floats per vertex).
    ///     Each weight corresponds to the bone at the same index in BoneIndices.
    ///     Weights should sum to 1.0 for each vertex.
    /// </summary>
    public float[]? BoneWeights { get; set; }

    public ushort BsDataFlags { get; set; }
}
