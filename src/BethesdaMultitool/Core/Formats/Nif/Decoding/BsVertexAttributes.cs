namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The VertexAttribute bits of a BSVertexDesc (nif.xml VertexAttribute, stored in bits 44 to 55 of the descriptor),
///     named once for both BSVertexData routes: the model reader's vertex decoders and the render route's
///     <c>BsVertexDataDecoder</c>.
/// </summary>
internal static class BsVertexAttributes
{
    /// <summary>nif.xml VertexAttribute bit 0, Vertex.</summary>
    public const int Vertex = 0x001;

    /// <summary>nif.xml VertexAttribute bit 1, UVs.</summary>
    public const int Uvs = 0x002;

    /// <summary>nif.xml VertexAttribute bit 3, Normals.</summary>
    public const int Normals = 0x008;

    /// <summary>nif.xml VertexAttribute bit 4, Tangents.</summary>
    public const int Tangents = 0x010;

    /// <summary>nif.xml VertexAttribute bit 5, Vertex_Colors.</summary>
    public const int VertexColors = 0x020;

    /// <summary>nif.xml VertexAttribute bit 6, Skinned.</summary>
    public const int Skinned = 0x040;

    /// <summary>nif.xml VertexAttribute bit 8, Eye_Data.</summary>
    public const int EyeData = 0x100;

    /// <summary>nif.xml VertexAttribute bit 10, Full_Precision (Skyrim SE positions are float32 whatever it says).</summary>
    public const int FullPrecision = 0x400;

    /// <summary>The attribute bits of a BSVertexDesc: its bits 44 to 55.</summary>
    /// <param name="descriptor">The 64-bit descriptor.</param>
    public static int Of(ulong descriptor)
    {
        return (int)((descriptor >> 44) & 0xFFF);
    }
}
