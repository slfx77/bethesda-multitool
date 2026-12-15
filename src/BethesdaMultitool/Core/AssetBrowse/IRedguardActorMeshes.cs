using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The meshes and textures one map's actors are drawn from: the software art of <c>3dart</c>
///     (<see cref="RedguardSoftwareActorMeshes" />) or the 3dfx art of <c>fxart</c>
///     (<see cref="RedguardFxActorMeshes" />).
/// </summary>
internal interface IRedguardActorMeshes : IDisposable
{
    /// <summary>One frame of a mesh of the map's ROB.</summary>
    /// <param name="stem">The mesh name, in any case.</param>
    /// <param name="frame">The zero-based frame.</param>
    /// <returns>The frame's triangles.</returns>
    /// <exception cref="FileNotFoundException">The ROB has no such mesh, or its file is missing.</exception>
    /// <exception cref="InvalidDataException">The mesh does not read, or has no such frame.</exception>
    XnGineTriangleMesh Resolve(string stem, int frame);

    /// <summary>What a mesh costs to draw, asked before any of its frames is converted.</summary>
    /// <param name="stem">The mesh name, in any case.</param>
    /// <param name="largestFrame">The largest frame that will be asked for.</param>
    /// <param name="remainingBytes">The source bytes still allowed.</param>
    /// <returns>The bytes read for it, and the points, faces and corners of one frame.</returns>
    /// <exception cref="NotSupportedException">The mesh is larger than <paramref name="remainingBytes" />.</exception>
    (int SourceBytes, long PoseElements) Measure(string stem, int largestFrame, int remainingBytes);

    /// <summary>Decodes the textures of some meshes, once each.</summary>
    /// <param name="meshes">The meshes that will be drawn.</param>
    /// <param name="generated">Receives each decoded texture under the path the result names.</param>
    /// <param name="notes">Receives where the colors come from and what did not decode.</param>
    /// <param name="token">Observed between the textures.</param>
    /// <returns>The texture of a mesh part's archive and record, or null when the meshes are drawn bare.</returns>
    Func<int, int, XnGineViewerTexture?>? ResolveTextures(IEnumerable<XnGineTriangleMesh> meshes,
        Dictionary<string, DecodedTexture> generated, List<string> notes, CancellationToken token);
}
