using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Where one strip's (a PS2 batch's, or the Xbox record's one strip) kept triangles lie in a
///     <see cref="BosLevelScenePacketMesh" />: its indices are a contiguous run that names only its own contiguous run of
///     vertices, because vertices are shared within a strip only.
/// </summary>
/// <param name="FirstIndex">The strip's first index.</param>
/// <param name="IndexCount">Its indices, three per kept triangle.</param>
/// <param name="FirstVertex">The strip's first vertex.</param>
/// <param name="VertexCount">Its vertices.</param>
internal readonly record struct BosLevelSceneStripRange(int FirstIndex, int IndexCount, int FirstVertex, int VertexCount);

/// <summary>
///     The mesh arrays of one distinct PS2 packet or Xbox mesh record at one texture size
///     (<see cref="BosLevelSceneGeometry.BuildMesh(BosLevelScenePacket, int, int)" />,
///     <see cref="BosLevelSceneGeometry.BuildMesh(BosLevelSceneMeshRecord, int, int)" />), built once and reused by every
///     element that names the packet or record and binds a texture of that size (spec 4.2: elements sharing a packet
///     always bind textures of identical size), with the counts the geometry row reports.
/// </summary>
internal sealed class BosLevelScenePacketMesh
{
    /// <summary>
    ///     The vertices: one per distinct (pool vertex, UV) of a batch's (PS2) or the record's (Xbox) kept triangles, in
    ///     first-use order.
    /// </summary>
    public required SceneVertex[] Vertices { get; init; }

    /// <summary>
    ///     Per vertex, its pool ordinal: its pool vertex's index plus the pool vertices of the strips before it (PS2: the
    ///     batches in order; Xbox: the record's vertex index), the index of its color in
    ///     <see cref="BosLevelSceneElementLight.Colors" /> (slice S11).
    /// </summary>
    public int[] VertexSources { get; init; } = [];

    /// <summary>The triangle indices, three per kept triangle, oriented (<see cref="BosLevelSceneFormat.OrientationRuleId" />).</summary>
    public required int[] Indices { get; init; }

    /// <summary>Per strip, in order (one per PS2 batch, one for the Xbox record), where its triangles lie.</summary>
    public IReadOnlyList<BosLevelSceneStripRange> Strips { get; init; } = [];

    /// <summary>The texture width the UVs are normalized by, or 0 for the stored units (no texture).</summary>
    public required int Width { get; init; }

    /// <summary>The texture height the UVs are normalized by, or 0 for the stored units (no texture).</summary>
    public required int Height { get; init; }

    /// <summary>Kept triangles whose stored normal sum agreed with their strip order.</summary>
    public required int Agreed { get; init; }

    /// <summary>Kept triangles whose stored normal sum opposed their strip order: corners 2 and 3 were swapped.</summary>
    public required int Flipped { get; init; }

    /// <summary>Kept triangles of zero area (g = 0): strip order kept.</summary>
    public required int ZeroArea { get; init; }

    /// <summary>Kept triangles whose three stored normals sum to zero: strip order kept.</summary>
    public required int ZeroNormalSum { get; init; }

    /// <summary>Kept triangles whose geometric normal is perpendicular to the stored sum (g . s = 0): strip order kept.</summary>
    public required int Perpendicular { get; init; }

    /// <summary>Pool vertices whose stored normal is zero.</summary>
    public required int ZeroNormals { get; init; }

    /// <summary>
    ///     Pool vertices whose stored normal is shorter than the console's threshold
    ///     (<see cref="BosLevelSceneFormat.ShortNormalLength" /> on the PS2,
    ///     <see cref="BosLevelSceneFormat.XboxShortNormalLength" /> on the Xbox).
    /// </summary>
    public required int ShortNormals { get; init; }

    /// <summary>Zero or short normals recomputed from their incident triangles.</summary>
    public required int RepairedNormals { get; init; }

    /// <summary>Zero or short normals whose incident triangles all have zero area: +Z.</summary>
    public required int FallbackNormals { get; init; }

    /// <summary>Kept-triangle corners whose PS2 slot carried no UV (0 on retail; never on the Xbox): UV (0, 0).</summary>
    public required int CornersWithoutUv { get; init; }

    /// <summary>The primitive's normal provenance: authored, or derived by the repair rule when any normal was repaired.</summary>
    public SceneNormalProvenance NormalProvenance => RepairedNormals + FallbackNormals == 0
        ? new SceneNormalProvenance(SceneNormalProvenanceKind.Authored)
        : new SceneNormalProvenance(SceneNormalProvenanceKind.DerivedSmooth, BosLevelSceneFormat.NormalRepairRuleId);

    /// <summary>Kept triangles.</summary>
    public int Triangles => Indices.Length / 3;

    /// <summary>Kept triangles of the strips named by <paramref name="strips" />.</summary>
    /// <param name="strips">Strip indices into <see cref="Strips" />.</param>
    /// <returns>The triangle count.</returns>
    public int TrianglesOf(List<int> strips)
    {
        ArgumentNullException.ThrowIfNull(strips);
        var count = 0;
        foreach (var strip in strips)
        {
            count += Strips[strip].IndexCount / 3;
        }

        return count;
    }

    /// <summary>
    ///     The vertices and indices of the strips named by <paramref name="strips" />, in strip order, the indices rebased
    ///     onto the returned vertices: the same triangles, vertices and order the whole arrays hold for those strips.
    /// </summary>
    /// <param name="strips">Strip indices into <see cref="Strips" />, ascending.</param>
    /// <returns>The part's vertices and indices.</returns>
    public (SceneVertex[] Vertices, int[] Indices) Part(List<int> strips)
    {
        ArgumentNullException.ThrowIfNull(strips);
        var vertices = new List<SceneVertex>();
        var indices = new List<int>();
        foreach (var index in strips.Order())
        {
            var strip = Strips[index];
            var rebase = vertices.Count - strip.FirstVertex;
            vertices.AddRange(new ArraySegment<SceneVertex>(Vertices, strip.FirstVertex, strip.VertexCount));
            for (var i = strip.FirstIndex; i < strip.FirstIndex + strip.IndexCount; i++)
            {
                indices.Add(Indices[i] + rebase);
            }
        }

        return ([.. vertices], [.. indices]);
    }
}
