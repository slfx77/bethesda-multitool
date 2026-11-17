using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;

/// <summary>
///     FALL.EXE's plane texture rule (DF-PLANE-UV, 2026-11-16; <see cref="DaggerfallPlaneTextureRule" />) on the retail
///     planes the read and the verifier pinned, rebuilt by <see cref="DaggerfallPlaneFixtures" />. Every expected value
///     is the read's (<c>TestOutput/matrix-plan-20261116/DF-PLANE-UV/READ.md</c>, "For a writer": the program's
///     emulated gradients) or worked out by hand from it in the test's comments; each is paired with the near miss it
///     rejects.
/// </summary>
public sealed class DaggerfallPlaneTextureRuleTests
{
    /// <summary>2^29, the gradient component of one texel per world unit (16 stored units per 256 native).</summary>
    private const long OneTexelPerUnit = 536_870_912;

    /// <summary>21818's eight corners in stored units, from the wrapped gradients (READ.md "For a writer").</summary>
    private static readonly (int U, int V)[] Expected21818 =
    [
        (16384, 0),
        (17408, 1024),
        (16384, 1024),
        (15360, 1024),
        (14336, 0),
        (13312, -1024),
        (14336, -1024),
        (15360, -1024)
    ];

    /// <summary>The 21818 plane's stored words as the record holds them, in either layout.</summary>
    private static readonly XnGineCornerUv[] Stored21818 =
    [
        new XnGineCornerUv(16384, 0),
        new XnGineCornerUv(-15360, 1024),
        new XnGineCornerUv(-1024, 0),
        new XnGineCornerUv(-1024, 1024),
        new XnGineCornerUv(0, 0),
        new XnGineCornerUv(0, 0),
        new XnGineCornerUv(0, 0),
        new XnGineCornerUv(0, 0)
    ];

    /// <summary>
    ///     21818: the program's gradients are Gu = (2^29, 0, 2^29) and Gv = (0, 0, 2^29); unwrapped, Gu.z would be
    ///     -15360 x 2^19 = -8,053,063,680, which is +2^29 modulo 2^32. Every corner takes the wrapped value. Near miss:
    ///     the plain differences (the unwrapped gradient) put corner 1 at u = 16384 - 15360 = 1024 and stretch u 15 to
    ///     1 along z (du/dz = -15 du/dx), which the pins reject.
    /// </summary>
    [Fact]
    public void Record21818_TakesTheWrappedGradient_AtEveryCorner()
    {
        var mesh = XnGineMesh.Parse(DaggerfallPlaneFixtures.Record21818(), 21818, XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram);

        var plane = DaggerfallPlaneTextureRule.ForPlane(mesh, mesh.Planes[0]);

        Assert.NotNull(plane);
        Assert.Equal(new DaggerfallGradientVector(OneTexelPerUnit, 0, OneTexelPerUnit), plane.Gradient.U);
        Assert.Equal(new DaggerfallGradientVector(0, 0, OneTexelPerUnit), plane.Gradient.V);
        Assert.Equal(new DaggerfallGradientVector(OneTexelPerUnit, 0, -8_053_063_680), plane.Gradient.UnwrappedU);
        Assert.Equal(plane.Gradient.V, plane.Gradient.UnwrappedV);
        Assert.True(plane.Gradient.UWraps);
        Assert.False(plane.Gradient.VWraps);
        Assert.Equal(Expected21818, plane.Corners);

        // Near miss: the plain differences, 15 to 1 along z, and corner 1 at 1024.
        Assert.Equal(-15, plane.Gradient.UnwrappedU.Z / plane.Gradient.UnwrappedU.X);
        Assert.Equal(1, plane.Gradient.U.Z / plane.Gradient.U.X);
        var plainCorner1 = 16384 + (int)(plane.Gradient.UnwrappedU.Dot(0, 0, 16384) / ((Int128)1 << 33));
        Assert.Equal(1024, plainCorner1);
        Assert.NotEqual(Expected21818[1].U, plainCorner1);
    }

    /// <summary>
    ///     Record 130's plane 24, a plane whose gradients do not wrap but whose corner and edge vectors exercise every
    ///     step of the arithmetic (t is not 0: the second edge (4096, 0, -4096) is orthogonalized against the first (0,
    ///     0, 139264)): the read's census values Gu = (-419430400, 0, 102400), Gv = (0, 0, -442122240), wrapped and
    ///     unwrapped alike (the verifier's <c>out/unfold.txt</c>). Near miss: the reference's unfold folds corner 1's v
    ///     of -7168 to 1024, whose v gradient (505413632, 0, 63036928) the program never computes.
    /// </summary>
    [Fact]
    public void Record130Plane24_DoesNotWrap_AndIsThePlainGradient()
    {
        var mesh = XnGineMesh.Parse(DaggerfallPlaneFixtures.Record130Plane24(), 130, XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram);

        var plane = DaggerfallPlaneTextureRule.ForPlane(mesh, mesh.Planes[0]);

        Assert.NotNull(plane);
        Assert.Equal(new DaggerfallGradientVector(-419_430_400, 0, 102_400), plane.Gradient.U);
        Assert.Equal(new DaggerfallGradientVector(0, 0, -442_122_240), plane.Gradient.V);
        Assert.False(plane.Gradient.Wraps);
        Assert.NotEqual(new DaggerfallGradientVector(505_413_632, 0, 63_036_928), plane.Gradient.V);
    }

    /// <summary>
    ///     The decomposer, through Daggerfall's own handling: 21818's square keeps corners 1, 3, 5 and 7 (the midpoints
    ///     are collinear) and draws them at texels u 1088, 960, 832, 960 and v 64, 64, -64, -64: one texel per world
    ///     unit, sheared 45 degrees (READ.md Q4). Near miss: the reference reading of the same bytes (Reference
    ///     handling, id 21818, no unfold at 905 and above) puts corner 1 at u 64 and corner 5 far beyond 832.
    /// </summary>
    [Fact]
    public void Decompose_Record21818_DrawsTheProgramsShear()
    {
        var bytes = DaggerfallPlaneFixtures.Record21818();

        var program = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 21818, XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram));

        var sub = Assert.Single(program.SubMeshes);
        Assert.Equal((31, 1), (sub.TextureArchive, sub.TextureRecord));
        Assert.Equal(4, sub.Vertices.Count);
        Assert.Equal(new Vector2(1088, 64), TexelAt(sub, 64, 64));
        Assert.Equal(new Vector2(960, 64), TexelAt(sub, -64, 64));
        Assert.Equal(new Vector2(832, -64), TexelAt(sub, -64, -64));
        Assert.Equal(new Vector2(960, -64), TexelAt(sub, 64, -64));

        var reference = Assert.Single(XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 21818)).SubMeshes);
        Assert.Equal(new Vector2(64, 64), TexelAt(reference, 64, 64));
        Assert.NotEqual(new Vector2(832, -64), TexelAt(reference, -64, -64));
    }

    /// <summary>
    ///     21811's plane 3: only u wraps (Gu = (0, 0, 2^29), Gv = (2^29, 0, 2^29) as stored); kept corners 1, 2, 4, 5
    ///     at stored (17408, 1024), (17408, 0), (15360, -2048), (15360, -1024), so texels u 1088, 1088, 960, 960 and v
    ///     64, 0, -128, -64. The v values are today's (accumulated, then fitted), which the wrapped v gradient equals.
    ///     Near miss: the plain reading puts corner 1's u at 16384 - 15360 = 1024, texel 64.
    /// </summary>
    [Fact]
    public void Decompose_Record21811Plane3_TakesTheWrappedUOnly()
    {
        var mesh = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(DaggerfallPlaneFixtures.Record21811Plane3(), 21811,
            XnGineMeshLayout.Daggerfall, uvHandling: XnGineUvHandling.DaggerfallProgram));

        var sub = Assert.Single(mesh.SubMeshes);
        Assert.Equal(4, sub.Vertices.Count);
        Assert.Equal(new Vector2(1088, 64), TexelAt(sub, 64, -64));
        Assert.Equal(new Vector2(1088, 0), TexelAt(sub, 0, -64));
        Assert.Equal(new Vector2(960, -128), TexelAt(sub, 0, -192));
        Assert.Equal(new Vector2(960, -64), TexelAt(sub, 64, -192));
        Assert.NotEqual(64f, TexelAt(sub, 64, -64).X);
    }

    /// <summary>
    ///     The control: 21811's plane 1, whose gradients do not wrap, comes out of Daggerfall's handling exactly as the
    ///     reference reading draws it, vertex for vertex: (u, v) texels (64, 64), (64, 0), (0, 0), (0, 64) at its four
    ///     corners. A rule that recomputed every plane from the gradient (rounding included) could still pass the
    ///     values; the exact equality of every vertex pins "unchanged".
    /// </summary>
    [Fact]
    public void Decompose_Record21811Plane1_TheControl_IsUnchanged()
    {
        var bytes = DaggerfallPlaneFixtures.Record21811Plane1();
        var parsed = XnGineMesh.Parse(bytes, 21811, XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram);

        Assert.False(DaggerfallPlaneTextureRule.ForPlane(parsed, parsed.Planes[0])!.Gradient.Wraps);
        var program = Assert.Single(XnGineMeshDecomposer.Decompose(parsed).SubMeshes);
        var reference = Assert.Single(XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 21811)).SubMeshes);

        Assert.Equal(reference.Vertices, program.Vertices);
        Assert.Equal(reference.Indices, program.Indices);
        Assert.Equal(new Vector2(64, 64), TexelAt(program, 0, 0));
        Assert.Equal(new Vector2(64, 0), TexelAt(program, -64, 0));
        Assert.Equal(new Vector2(0, 0), TexelAt(program, -64, -64));
        Assert.Equal(new Vector2(0, 64), TexelAt(program, 0, -64));
    }

    /// <summary>
    ///     Record 130's plane 24, below id 905: the program draws the stored values, so corner 1 is at stored (5120 +
    ///     0, 7168 - 7168) = texel (320, 0). Near miss: the reference reading of id 130 folds corner 1's v of -7168 to
    ///     1024 and draws it at (7168 + 1024) / 16 = 512.
    /// </summary>
    [Fact]
    public void Decompose_Record130Plane24_TakesNoUnfold()
    {
        var bytes = DaggerfallPlaneFixtures.Record130Plane24();

        var program = Assert.Single(XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 130,
            XnGineMeshLayout.Daggerfall, uvHandling: XnGineUvHandling.DaggerfallProgram)).SubMeshes);
        var reference = Assert.Single(XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 130)).SubMeshes);

        var corner1 = new Vector3(-53248, -33024, 69632) / XnGineMesh.PointDivisor;
        Assert.Equal(new Vector2(320, 0), VertexAt(program, corner1).TexelUv);
        Assert.Equal(new Vector2(320, 512), VertexAt(reference, corner1).TexelUv);
    }

    /// <summary>
    ///     Battlespire and Redguard keep exactly today's rule on the plane Daggerfall's rule changes most: the 21818
    ///     plane read with Battlespire's 10-byte headers (id 0, Reference handling: the unfold never reaches that
    ///     layout) and with the 8-byte headers as a Redguard ROB segment or loose file is read (id 0, Reference
    ///     handling: the unfold folds 16384 to 0 and -15360 to 1024). Each decomposed vertex equals the independent
    ///     reference rule (<see cref="XnGineUvRule" />, which agrees with the decomposer by construction of the A3x
    ///     comparison) on the same stored values; corner 1 sits at texel u 64 on both, never Daggerfall's 1088.
    ///     Daggerfall's handling is refused on Battlespire's layout.
    /// </summary>
    [Fact]
    public void BattlespireAndRedguard_KeepTheReferenceRule()
    {
        var battlespire = XnGineMesh.Parse(DaggerfallPlaneFixtures.Record21818(10), 0, XnGineMeshLayout.Battlespire);
        var redguard = XnGineMesh.Parse(DaggerfallPlaneFixtures.Record21818(), 0, XnGineMeshLayout.Daggerfall);

        AssertReferenceRule(battlespire, unfold: false);
        AssertReferenceRule(redguard, unfold: true);
        var battlespireSub = Assert.Single(XnGineMeshDecomposer.Decompose(battlespire).SubMeshes);
        var redguardSub = Assert.Single(XnGineMeshDecomposer.Decompose(redguard).SubMeshes);
        Assert.Equal(64f, TexelAt(battlespireSub, 64, 64).X);
        Assert.Equal(64f, TexelAt(redguardSub, 64, 64).X);
        Assert.Throws<ArgumentException>(() => XnGineMesh.Parse(DaggerfallPlaneFixtures.Record21818(10), 0,
            XnGineMeshLayout.Battlespire, uvHandling: XnGineUvHandling.DaggerfallProgram));
    }

    /// <summary>
    ///     UNCHANGED, COUNTED (DF-PLANE-UV remainder): a texture whose size is not a power of two repeats at its
    ///     PICTURE's size in the app (the viewer divides texel UVs by the picture's width and height), while FALL.EXE
    ///     masks such a size with 0xFF, a 256-texel wrap that reads past the picture to memory neither read established
    ///     (1,409 retail gradient planes, 15 of them wrapping). A texture holding a 0 texel (192 textures, 16,429
    ///     planes), whose mask the program does not write, takes the same path: the adapter never sees pixels. A
    ///     48-texel picture: texel u 96 is UV 2, not the 0.375 a 256-texel wrap would give. When either read is done,
    ///     this pin moves on purpose.
    /// </summary>
    [Fact]
    public void NonPowerOfTwoTexture_RepeatsAtThePictureSize_Unchanged()
    {
        var vertices = new[]
        {
            new XnGineVertex(Vector3.Zero, Vector3.UnitY, new Vector2(0, 0)),
            new XnGineVertex(Vector3.UnitX, Vector3.UnitY, new Vector2(96, 0)),
            new XnGineVertex(Vector3.UnitZ, Vector3.UnitY, new Vector2(0, 48))
        };
        var mesh = new XnGineTriangleMesh(21818, 1f, Vector3.One, [new XnGineSubMesh(31, 1, vertices, [0, 1, 2])]);

        var scene = XnGineViewerSceneAdapter.ToViewerScene(mesh, "NPOT",
            (_, _) => new XnGineViewerTexture("daggerfall/texture/031/1", 48, 48));

        var uvs = Assert.Single(scene.MeshParts).Submesh.UVs;
        Assert.NotNull(uvs);
        Assert.Equal(2f, uvs[2]);
        Assert.Equal(1f, uvs[5]);
        Assert.NotEqual(96f / 256, uvs[2]);
    }

    /// <summary>The texel UV of the one vertex at world (x, 0, z).</summary>
    private static Vector2 TexelAt(XnGineSubMesh sub, float x, float z)
    {
        return VertexAt(sub, new Vector3(x, 0, z)).TexelUv;
    }

    /// <summary>The one vertex at a world position.</summary>
    private static XnGineVertex VertexAt(XnGineSubMesh sub, Vector3 position)
    {
        return Assert.Single(sub.Vertices, vertex => vertex.Position == position);
    }

    /// <summary>
    ///     Every decomposed vertex of a one-plane mesh carries the reference rule's value at its corner (divided by
    ///     16), the rule computed independently from the record's own stored words.
    /// </summary>
    private static void AssertReferenceRule(XnGineMesh mesh, bool unfold)
    {
        var plane = Assert.Single(mesh.Planes);
        var corners = plane.Points.Select(corner => mesh.Points[corner.PointIndex]).ToList();
        var rule = XnGineUvRule.Compute(XnGineTriangulation.CornerVectors(corners), Stored21818, unfold);
        var sub = Assert.Single(XnGineMeshDecomposer.Decompose(mesh).SubMeshes);
        Assert.Equal(4, sub.Vertices.Count);
        foreach (var vertex in sub.Vertices)
        {
            var q = corners.FindIndex(point =>
                new Vector3(point.X, point.Y, point.Z) / XnGineMesh.PointDivisor == vertex.Position);
            Assert.True(q >= 0, "a decomposed vertex names no corner of the plane");
            Assert.Equal(new Vector2(rule.Values[q].U / 16f, rule.Values[q].V / 16f), vertex.TexelUv);
        }
    }
}
