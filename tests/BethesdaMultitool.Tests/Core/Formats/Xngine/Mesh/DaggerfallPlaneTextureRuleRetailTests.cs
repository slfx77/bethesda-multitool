using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): FALL.EXE's plane texture rule over the installed ARCH3D.BSA against the census
///     the read and the verifier made independently (DF-PLANE-UV, 2026-11-16; <c>verify/VERIFY.md</c> V6 and V7):
///     191,323 planes with a gradient, 5,182 of them wrapping in 766 records, 657 of those planes in 144 records below
///     id 905.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DaggerfallPlaneTextureRuleRetailTests
{
    /// <summary>21818's eight corners in stored units on the retail record (READ.md "For a writer").</summary>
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

    /// <summary>
    ///     The census, three ways. (1) Planes: the rule's own wrap test equals the read's numbers exactly. (2) Planes
    ///     whose drawn values change against the PLAIN rule (stored values, no unfold, today's accumulation and fit, as
    ///     the reader computes them): exactly the 5,182 wrapping planes, because a non-wrapping plane keeps today's
    ///     values bit for bit and a wrapping one moves at least one corner. (3) Records whose decomposed mesh (the
    ///     pane's, the tile's and the exports' geometry) differs from the plain reading: the 766. Against TODAY's rule,
    ///     which also unfolds below id 905, the count is printed, not pinned: it adds the non-wrapping planes the
    ///     unfold moved (269 on corner 0 alone, invisible modulo the texture, and 130's plane 24) and keeps a wrapping
    ///     plane only where the unfolded values equal the program's at every corner (at most the verifier's 46).
    /// </summary>
    [Fact]
    public void Arch3d_WrapCensus_EqualsTheReadAndTheVerifier()
    {
        var archive = OpenArchive();
        int gradientPlanes = 0, wrappingPlanes = 0, wrappingBelow905 = 0, changedAgainstPlain = 0;
        int changedAgainstToday = 0, changedRecords = 0;
        var wrappingRecords = new HashSet<int>();
        var below905Records = new HashSet<int>();
        for (var i = 0; i < archive.Count; i++)
        {
            var id = archive.RecordId(i);
            var program = archive.Parse(i);
            Assert.Equal(XnGineUvHandling.DaggerfallProgram, program.UvHandling);
            foreach (var plane in program.Planes)
            {
                if (DaggerfallPlaneTextureRule.ForPlane(program, plane) is not { } rule)
                {
                    continue;
                }

                gradientPlanes++;
                var corners = plane.Points.Select(corner => program.Points[corner.PointIndex]).ToList();
                var vectors = XnGineTriangulation.CornerVectors(corners);
                var stored = plane.Points.Select(static corner => new XnGineCornerUv(corner.U, corner.V)).ToArray();
                var plain = XnGineUvRule.Compute(vectors, stored, unfold: false).Values;
                var today = XnGineUvRule.Compute(vectors, stored, unfold: id < XnGineMesh.PackedUvObjectIdLimit).Values;
                var drawn = plain.Select((value, q) => new XnGineCornerUv(
                    rule.Gradient.UWraps ? rule.Corners[q].U : value.U,
                    rule.Gradient.VWraps ? rule.Corners[q].V : value.V)).ToArray();
                changedAgainstPlain += drawn.SequenceEqual(plain) ? 0 : 1;
                changedAgainstToday += drawn.SequenceEqual(today) ? 0 : 1;
                if (!rule.Gradient.Wraps)
                {
                    continue;
                }

                wrappingPlanes++;
                wrappingRecords.Add(i);
                if (id < XnGineMesh.PackedUvObjectIdLimit)
                {
                    wrappingBelow905++;
                    below905Records.Add(i);
                }
            }

            var plainMesh = XnGineMesh.Parse(archive.RecordBytes(i), id, XnGineMeshLayout.Daggerfall,
                uvHandling: XnGineUvHandling.Stored);
            var drawnMesh = XnGineMeshDecomposer.Decompose(program);
            changedRecords += SameUvs(drawnMesh, XnGineMeshDecomposer.Decompose(plainMesh)) ? 0 : 1;
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"gradient planes {gradientPlanes}; wrapping {wrappingPlanes} in {wrappingRecords.Count} records " +
            $"({wrappingBelow905} below 905 in {below905Records.Count}); drawn values changed against the plain rule " +
            $"{changedAgainstPlain}, against today's (unfolding) rule {changedAgainstToday}; decomposed records " +
            $"changed {changedRecords}"));
        Assert.Equal(191_323, gradientPlanes);
        Assert.Equal(5_182, wrappingPlanes);
        Assert.Equal(766, wrappingRecords.Count);
        Assert.Equal(657, wrappingBelow905);
        Assert.Equal(144, below905Records.Count);
        Assert.Equal(5_182, changedAgainstPlain);
        Assert.Equal(766, changedRecords);
    }

    /// <summary>
    ///     DF-PLANE-UV fix B3 (b), a PREDICTION from the lane's decoder (the verifier's ARCH3D walk with the parser's
    ///     unfold transcribed; scratch b3.py, 2026-11-16): the planes below id 905 that lose the app's former unfold,
    ///     counted as the planes with a texture word of 0x100 or more and at least three corners whose corner 0 to 2
    ///     values the REFERENCE parse (<c>XnGineMesh.Parse(bytes, id)</c>) changes: 411 planes in 110 records; 141 of
    ///     them wrap (so they are among the 5,182 already), 270 do not: 269 whose only changed value is on corner 0 (by
    ///     a multiple of 8192 stored units, 512 texels: invisible on every one of them, all on power-of-two textures,
    ///     but the exported values and the tile digests change), in 24 records (the reviewer's count too), and record
    ///     130's plane 24 (corner 1's v: a visible change, the program's value). No solid plane (word below 0x100) has
    ///     a value the unfold changes.
    /// </summary>
    [Fact]
    public void Arch3d_UnfoldLossBelow905_IsTheLanesCount()
    {
        var archive = OpenArchive();
        int changed = 0, wrapping = 0, cornerZeroOnly = 0, cornerOneOrTwo = 0, solid = 0;
        var records = new HashSet<int>();
        var cornerZeroRecords = new HashSet<int>();
        for (var i = 0; i < archive.Count; i++)
        {
            var id = archive.RecordId(i);
            if (id >= XnGineMesh.PackedUvObjectIdLimit)
            {
                continue;
            }

            var program = archive.Parse(i);
            var reference = XnGineMesh.Parse(archive.RecordBytes(i), id);
            for (var k = 0; k < program.Planes.Count; k++)
            {
                var stored = program.Planes[k].Points;
                var unfolded = reference.Planes[k].Points;
                if (stored.Count < 3)
                {
                    continue;
                }

                var moved = Enumerable.Range(0, 3).Where(q => stored[q] != unfolded[q]).ToList();
                if (moved.Count == 0)
                {
                    continue;
                }

                if (program.Planes[k].TextureBits < DaggerfallPlaneTextureRule.MinimumTextureWord)
                {
                    solid++;
                    continue;
                }

                changed++;
                records.Add(i);
                if (DaggerfallPlaneTextureRule.ForPlane(program, program.Planes[k]) is { Gradient.Wraps: true })
                {
                    wrapping++;
                }
                else if (moved.SequenceEqual([0]))
                {
                    cornerZeroOnly++;
                    cornerZeroRecords.Add(i);
                }
                else
                {
                    cornerOneOrTwo++;
                }
            }
        }

        Assert.Equal(411, changed);
        Assert.Equal(110, records.Count);
        Assert.Equal(141, wrapping);
        Assert.Equal(269, cornerZeroOnly);
        Assert.Equal(24, cornerZeroRecords.Count);
        Assert.Equal(1, cornerOneOrTwo);
        Assert.Equal(0, solid);
    }

    /// <summary>
    ///     The retail 21818: its one plane's corners are the read's, and its decomposed square draws u 1088, 960, 832,
    ///     960 and v 64, 64, -64, -64 texels at its four corners. Near miss: the plain differences' corner 1 at u 64.
    /// </summary>
    [Fact]
    public void Record21818_RetailCorners()
    {
        var archive = OpenArchive();
        var index = archive.IndexOf(21818);
        Assert.True(index >= 0, "ARCH3D.BSA has no record 21818");
        var mesh = archive.Parse(index);

        var rule = DaggerfallPlaneTextureRule.ForPlane(mesh, Assert.Single(mesh.Planes));

        Assert.NotNull(rule);
        Assert.Equal(Expected21818, rule.Corners);
        var sub = Assert.Single(XnGineMeshDecomposer.Decompose(mesh).SubMeshes);
        var texels = sub.Vertices.ToDictionary(static v => (v.Position.X, v.Position.Z), static v => v.TexelUv);
        Assert.Equal(new Vector2(1088, 64), texels[(64f, 64f)]);
        Assert.Equal(new Vector2(960, 64), texels[(-64f, 64f)]);
        Assert.Equal(new Vector2(832, -64), texels[(-64f, -64f)]);
        Assert.Equal(new Vector2(960, -64), texels[(64f, -64f)]);
        Assert.NotEqual(64f, texels[(64f, 64f)].X);
    }

    private static DaggerfallArch3DFile OpenArchive()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(root, DaggerfallArch3DFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("ARCH3D.BSA"));
        return DaggerfallArch3DFile.Open(path);
    }

    /// <summary>Whether two decompositions of one record carry the same texel UV at every vertex.</summary>
    private static bool SameUvs(XnGineTriangleMesh a, XnGineTriangleMesh b)
    {
        return a.SubMeshes.Count == b.SubMeshes.Count &&
               a.SubMeshes.Zip(b.SubMeshes).All(static pair =>
                   pair.First.Vertices.Select(static v => v.TexelUv).SequenceEqual(
                       pair.Second.Vertices.Select(static v => v.TexelUv)));
    }
}
