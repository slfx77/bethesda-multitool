using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's <c>.3DC</c> expander and UV builder as the reader restates them (RG-3DC, 2026-10-28;
///     docs/formats/redguard-rg-exe-3dc-20261028.md): the width from the flags (R1), the key frame and the delta shift
///     (R2), the 10-bit normal fields and the shifted plane data (R3), corner 0's shift (R4), the builder 0x348363 and the
///     recovery of the shared corner-1/corner-2 words (R5), the corner UVs a frame's mesh takes (R6) and the cell index
///     (C5). Every expected value is worked out by hand or comes from the design's test vectors
///     (<c>design/out/test_vectors.json</c>, computed with the verifier's replica of 0x348363, which equals the emulated
///     function on 2,258 of 2,258 static planes); each test carries the near miss that must fail.
/// </summary>
public sealed class Redguard3dcExpanderTests
{
    /// <summary>Plane A's three frames: an ordinary triangle whose middle and last corners move.</summary>
    private static readonly (int X, int Y, int Z)[][] PlaneA =
    [
        [(0, 0, 0), (4096, 0, 0), (4096, 4096, 0)],
        [(0, 0, 0), (4096, 512, 0), (4096, 4096, 256)],
        [(0, 0, 0), (3584, -768, 128), (4096, 4096, -512)]
    ];

    /// <summary>Plane A's stored gradients per frame (words u (37, -91), v (5, 12)), wide (int32) form.</summary>
    private static readonly int[][] GradientsA =
    [
        [77594624, -190840832, 0, 10485760, 25165824, 0],
        [104408908, -214578041, -16258616, 6748944, 29902659, 2075568],
        [53067382, -162436659, 21884435, 16278992, 19615719, -2475779]
    ];

    /// <summary>Plane A's stored gradients per frame, narrow form (each gradient's arithmetic &gt;&gt; 16).</summary>
    private static readonly int[][] NarrowA =
    [
        [1184, -2912, 0, 160, 384, 0],
        [1593, -3275, -249, 102, 456, 31],
        [809, -2479, 333, 248, 299, -38]
    ];

    /// <summary>Plane B's three frames: a 16-unit first edge, so a x e1n wraps past 2^32 more than once.</summary>
    private static readonly (int X, int Y, int Z)[][] PlaneB =
    [
        [(0, 0, 0), (16, 0, 0), (16, 2048, 0)],
        [(0, 0, 0), (16, 2, 0), (16, 2048, 64)],
        [(0, 0, 0), (16, -3, 1), (20, 2048, -32)]
    ];

    /// <summary>Plane B's stored gradients per frame (words u (32, 3), v (-40, 7)), wide form.</summary>
    private static readonly int[][] GradientsB =
    [
        [0, 12582912, 0, 0, 29360128, 0],
        [269475204, 18098524, -67632580, -343209561, 27677281, 86138345],
        [628083057, -7775181, 1059135438, -775098597, 60908529, -1324151974]
    ];

    /// <summary>Plane B's stored gradients per frame, narrow form.</summary>
    private static readonly int[][] NarrowB =
    [
        [0, 192, 0, 0, 448, 0],
        [4111, 276, -1032, -5237, 422, 1314],
        [9583, -119, 16161, -11828, 929, -20205]
    ];

    /// <summary>Corner 0's stored slot for (u0, v0) = (16, 32): (v &lt;&lt; 16 | u) &lt;&lt; 4 = 0x02000100.</summary>
    private const short StoredU0 = 0x0100;

    /// <summary>The high half of the same slot.</summary>
    private const short StoredV0 = 0x0200;

    /// <summary>
    ///     A stack carrying one textured triangle over a plane's three frames and its stored gradients: corner 0's slot
    ///     encodes (16, 32), and the corner-1 and corner-2 slots hold junk (1234, 5678 and -77, 99), standing for the
    ///     P0·N and plane-data pointer 0x348CB0 writes there.
    /// </summary>
    private static byte[] UvStack((int X, int Y, int Z)[][] frames, int[][] stored, bool wide)
    {
        var builder = new Redguard3DcTestStackBuilder("v2.6", wide);
        foreach (var (x, y, z) in frames[0])
        {
            builder.AddPoint(x, y, z);
        }

        builder.AddPlane(0x0182, [(0, StoredU0, StoredV0), (1, 1234, 5678), (2, -77, 99)]);
        for (var f = 1; f < frames.Length; f++)
        {
            builder.AddFrame(wide
                ? frames[f]
                : frames[f].Zip(frames[0], static (p, k) => (p.X - k.X, p.Y - k.Y, p.Z - k.Z)).ToArray());
        }

        for (var f = 0; f < frames.Length; f++)
        {
            builder.SetPlaneData(f, 0, stored[f]);
        }

        return builder.Build();
    }

    private static XnGineMeshPoint P((int X, int Y, int Z) point)
    {
        return new XnGineMeshPoint(point.X, point.Y, point.Z);
    }

    // ---- R1: the width.

    /// <summary>
    ///     Test 1: a 3-dword stack with flags 0x2011 reads narrow, a 4-dword stack with 0x4012 wide. Near miss: the same
    ///     narrow bytes under 0x4012 are refused, although they tile (the former reader accepted them by their tiling).
    /// </summary>
    [Fact]
    public void Width_IsTheFlagsBitZero()
    {
        static Redguard3DcTestStackBuilder Stack(bool wide)
        {
            var builder = new Redguard3DcTestStackBuilder("v2.6", wide);
            builder.AddPoint(0, 0, 0);
            builder.AddPoint(256, 0, 0);
            builder.AddPoint(0, 0, 256);
            builder.AddPlane(0x0083, [(0, 0, 0), (1, 0, 0), (2, 0, 0)]);
            builder.AddFrame(wide ? [(0, 0, 0), (256, 0, 0), (0, 0, 256)] : [(0, 0, 0), (0, 0, 0), (0, 0, 0)]);
            return builder;
        }

        var narrow = Redguard3DcFile.Parse(Stack(false).Build(), "N.3DC");
        Assert.Equal((false, 3, (ushort)0x2011), (narrow.WideFrames, narrow.FrameRecordDwords, narrow.PreambleFlags));
        var wide = Redguard3DcFile.Parse(Stack(true).Build(), "W.3DC");
        Assert.Equal((true, 4, (ushort)0x4012), (wide.WideFrames, wide.FrameRecordDwords, wide.PreambleFlags));

        var contradicted = Stack(false);
        contradicted.PreambleFlags = Redguard3DcTestStackBuilder.WideFlags;
        Assert.False(Redguard3DcFile.TryParse(contradicted.Build(), "X.3DC", out _, out var error));
        Assert.Contains("declare a wide stack but the frame table has 3-dword records", error, StringComparison.Ordinal);
    }

    // ---- R2: the key frame and the shift.

    /// <summary>
    ///     Test 2: a narrow stack with key frame K = 1 and shift S = 2, three frames: frame 1 is int32 points, frames 0
    ///     and 2 int16 deltas from frame 1 shifted left 2. Point 0 of frame 2 stores (3, -1, 0), so Pose(2) = Pose(1) +
    ///     (12, -4, 0); frame 0 stores (1, 1, 1), so Pose(0) = Pose(1) + (4, 4, 4). Near misses, each asserted different:
    ///     no shift (Pose(1) + (3, -1, 0)), accumulating frame 2 onto frame 0, and reading frame 0 as the key (its block as
    ///     int32 points). Frame 1's block is 12 bytes a point and frame 0's 6 (design review D4), and the file tiles.
    /// </summary>
    [Fact]
    public void NarrowFrame_IsKeyPlusShiftedDelta()
    {
        var builder = new Redguard3DcTestStackBuilder { KeyFrame = 1, DeltaShift = 2 };
        builder.AddPoint(100, 200, 300);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(0, 256, 0);
        builder.AddPlane(0x0083, [(0, 0, 0), (1, 0, 0), (2, 0, 0)]);
        builder.AddFrame([(1, 1, 1), (0, 0, 0), (0, 0, 0)]);
        builder.AddFrame([(3, -1, 0), (0, 0, 0), (0, 0, 0)]);
        var bytes = builder.Build();

        var file = Redguard3DcFile.Parse(bytes, "K.3DC");

        Assert.Equal((1, 1, 2), (file.KeyFrame, file.KeyFrameIndex, file.DeltaShift));
        Assert.Equal(new XnGineMeshPoint(100, 200, 300), file.KeyPose[0]);
        Assert.Equal(new XnGineMeshPoint(100, 200, 300), file.Pose(1)[0]);
        Assert.Equal(new XnGineMeshPoint(112, 196, 300), file.Pose(2)[0]);
        Assert.Equal(new XnGineMeshPoint(104, 204, 304), file.Pose(0)[0]);
        Assert.Equal(new XnGineMeshPoint(256, 0, 0), file.Pose(2)[1]);

        Assert.NotEqual(new XnGineMeshPoint(103, 199, 300), file.Pose(2)[0]);
        Assert.NotEqual(new XnGineMeshPoint(104 + 12, 204 - 4, 304), file.Pose(2)[0]);
        var asKey = new XnGineMeshPoint(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(builder.Layout.Points[0])),
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(builder.Layout.Points[0] + 4)),
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(builder.Layout.Points[0] + 8)));
        Assert.NotEqual(asKey, file.Pose(0)[0]);

        Assert.Equal(3 * Redguard3DcFile.WidePointLength, file.FrameBlocks(1).Points.Length);
        Assert.Equal(3 * Redguard3DcFile.NarrowPointLength, file.FrameBlocks(0).Points.Length);
        Assert.True(file.Tiling().TilesExactly);
        Assert.Equal([new XnGineMeshPoint(3, -1, 0), new XnGineMeshPoint(0, 0, 0), new XnGineMeshPoint(0, 0, 0)],
            file.NarrowDeltas(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.NarrowDeltas(1));

        // The morphing document takes absolute targets for such a file (frame 0 is its base, not the key).
        var document = Redguard3DcModelTestSupport.Read(bytes).Document;
        var target = Assert.Single(document.Meshes[0].Primitives).MorphTargets;
        Assert.All(target, static t => Assert.NotNull(t.AbsolutePositions));
    }

    // ---- R3: normals and plane data.

    /// <summary>
    ///     Test 3: the narrow normal word (-3 &amp; 0x3FF) &lt;&lt; 20 | (5 &amp; 0x3FF) &lt;&lt; 10 | (-512 &amp; 0x3FF)
    ///     decodes to (-3, 5, -512), through the file too. Near miss: x and z swapped, (-512, 5, -3).
    /// </summary>
    [Fact]
    public void NarrowNormal_IsTenBitFields()
    {
        var word = (uint)(-3 & 0x3FF) << 20 | (uint)(5 & 0x3FF) << 10 | (uint)(-512 & 0x3FF);
        Assert.Equal(new XnGineMeshPoint(-3, 5, -512), Redguard3DcFile.DecodeNarrowNormal(word));
        Assert.NotEqual(new XnGineMeshPoint(-512, 5, -3), Redguard3DcFile.DecodeNarrowNormal(word));

        var builder = new Redguard3DcTestStackBuilder();
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(0, 0, 256);
        builder.AddPlane(0x0083, [(0, 0, 0), (1, 0, 0), (2, 0, 0)]);
        builder.AddFrame([(0, 0, 0), (0, 0, 0), (0, 0, 0)]);
        builder.SetNormal(1, 0, -3, 5, -512);
        var file = Redguard3DcFile.Parse(builder.Build(), "N.3DC");
        Assert.Equal(new XnGineMeshPoint(-3, 5, -512), file.Normals(1)[0]);
    }

    /// <summary>
    ///     Test 4: narrow plane data (1184, -2912, 0, 160, 384, 0) decodes shifted left 16, (77594624, -190840832, 0,
    ///     10485760, 25165824, 0); a wide stack's int32 values come back verbatim. Near miss: the unshifted int16 reading.
    /// </summary>
    [Fact]
    public void PlaneData_NarrowHighHalvesWideVerbatim()
    {
        var narrow = Redguard3DcFile.Parse(UvStack(PlaneA, NarrowA, wide: false), "N.3DC");
        var expected = new Redguard3DcPlaneGradient(77594624, -190840832, 0, 10485760, 25165824, 0);
        Assert.Equal(expected, narrow.Gradients(0)[0]);
        Assert.NotEqual(new Redguard3DcPlaneGradient(1184, -2912, 0, 160, 384, 0), narrow.Gradients(0)[0]);

        var wide = Redguard3DcFile.Parse(UvStack(PlaneA, GradientsA, wide: true), "W.3DC");
        Assert.Equal(new Redguard3DcPlaneGradient(104408908, -214578041, -16258616, 6748944, 29902659, 2075568),
            wide.Gradients(1)[0]);
    }

    // ---- R4: corner 0.

    /// <summary>
    ///     Test 5: (u, v) = (-40, -7) stored as ((v &lt;&lt; 16 | (u &amp; 0xFFFF)) &lt;&lt; 4), the slot (-640, -97),
    ///     decodes to (-40, -7). Near misses: a logical shift gives v = 4089; no shift gives (-640, -97).
    /// </summary>
    [Fact]
    public void CornerZero_IsArithmeticShiftRightFour()
    {
        Assert.Equal((-40, -7), Redguard3DcFile.DecodeCornerZero(-640, -97));

        // The slot pair's dword: u -640 = 0xFD80 low, v -97 = 0xFF9F high.
        const uint dword = 0xFD80u | 0xFF9Fu << 16;
        var logical = dword >> 4;
        Assert.Equal(4089, (int)(logical >> 16));
        Assert.NotEqual((-640, -97), Redguard3DcFile.DecodeCornerZero(-640, -97));
        Assert.Equal((16, 32), Redguard3DcFile.DecodeCornerZero(StoredU0, StoredV0));
    }

    // ---- C3b / R5: the builder and the recovery.

    /// <summary>
    ///     Test 6: plane A's frame 0 basis is e1n (2^21, 0, 0), e2n (0, 2^21, 0), t 0, and words u (37, -91) and v (5, 12)
    ///     give exactly the stored gradients on all three frames. Near miss: the 2^32 scale (&lt;&lt; 24 for &lt;&lt; 25)
    ///     halves them: (38797312, -95420416, 0, 5242880, 12582912, 0).
    /// </summary>
    [Fact]
    public void Builder_MatchesTheReadArithmetic()
    {
        var basis = Redguard3DcUvWords.Basis(P(PlaneA[0][0]), P(PlaneA[0][1]), P(PlaneA[0][2]))!.Value;
        Assert.Equal(new Redguard3DcBasis(2097152, 0, 0, 0, 2097152, 0, 0), basis);

        for (var f = 0; f < 3; f++)
        {
            var frame = Redguard3DcUvWords.Basis(P(PlaneA[f][0]), P(PlaneA[f][1]), P(PlaneA[f][2]))!.Value;
            var u = Redguard3DcUvWords.Gradient(frame, 37, -91);
            var v = Redguard3DcUvWords.Gradient(frame, 5, 12);
            Assert.Equal(GradientsA[f], new[] { u.X, u.Y, u.Z, v.X, v.Y, v.Z });
        }

        // Near miss through the production arithmetic: the basis the << 24 scale builds (every e1n and e2n component
        // halved, t unchanged) gives the halved gradients, which reproduce no stored frame-0 component.
        var rival = basis with
        {
            E1X = basis.E1X >> 1, E1Y = basis.E1Y >> 1, E1Z = basis.E1Z >> 1,
            E2X = basis.E2X >> 1, E2Y = basis.E2Y >> 1, E2Z = basis.E2Z >> 1
        };
        var halvedU = Redguard3DcUvWords.Gradient(rival, 37, -91);
        var halvedV = Redguard3DcUvWords.Gradient(rival, 5, 12);
        Assert.Equal(new[] { 38797312, -95420416, 0, 5242880, 12582912, 0 },
            new[] { halvedU.X, halvedU.Y, halvedU.Z, halvedV.X, halvedV.Y, halvedV.Z });
        Assert.False(Redguard3DcUvWords.Reproduces(halvedU, GradientsA[0].AsSpan(0, 3), narrow: false));
        Assert.False(Redguard3DcUvWords.Reproduces(halvedV, GradientsA[0].AsSpan(3, 3), narrow: false));
        Assert.Null(Redguard3DcUvWords.Basis(new XnGineMeshPoint(5, 5, 5), new XnGineMeshPoint(5, 5, 5),
            new XnGineMeshPoint(9, 9, 9)));
    }

    /// <summary>
    ///     Test 7: a wide and a narrow stack carrying plane A's three frames and stored gradients recover u (37, -91) and v
    ///     (5, 12) at stage 1, every frame reproduced, and corner 0 (16, 32) from its slot; the stale corner-1/corner-2
    ///     slots play no part. Near miss: the keyframe reading (frame 0's basis for every frame) reproduces 1 of 3 frames.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recovery_SharedWordsReproduceEveryFrame(bool wide)
    {
        var stored = wide ? GradientsA : NarrowA;
        var file = Redguard3DcFile.Parse(UvStack(PlaneA, stored, wide), "A.3DC");

        var plane = Assert.Single(file.UvWords.Planes)!;
        Assert.Equal((16, 32, 37, -91, 5, 12), (plane.U0, plane.V0, plane.U1, plane.U2, plane.V1, plane.V2));
        Assert.Equal((Redguard3DcUvStage.Sampled, Redguard3DcUvStage.Sampled), (plane.UStage, plane.VStage));
        Assert.Equal((3, 3), (plane.ValidFrames, plane.ReproducedFrames));
        Assert.Equal((1, 1, 0, 0), (file.UvWords.TexturedPlanes, file.UvWords.ExactPlanes, file.UvWords.PartialPlanes,
            file.UvWords.UnrecoveredPlanes));

        var key = Redguard3DcUvWords.Basis(P(PlaneA[0][0]), P(PlaneA[0][1]), P(PlaneA[0][2]))!.Value;
        var keyframeReading = Enumerable.Range(0, 3).Count(f =>
            Redguard3DcUvWords.Reproduces(Redguard3DcUvWords.Gradient(key, 37, -91), stored[f].AsSpan(0, 3), !wide) &&
            Redguard3DcUvWords.Reproduces(Redguard3DcUvWords.Gradient(key, 5, 12), stored[f].AsSpan(3, 3), !wide));
        Assert.Equal(1, keyframeReading);
    }

    /// <summary>
    ///     Test 8: plane B (a 16-unit first edge; frame 0's true u x-component is 17,179,869,184 = 4 x 2^32, stored 0)
    ///     recovers u (32, 3) and v (-40, 7) at stage 2 on both widths. Near miss: the true pair is not among frame 0's
    ///     window-1 candidates, and no window-1 candidate reproduces every frame.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recovery_WrapsBeyondOneTurnNeedStageTwo(bool wide)
    {
        var stored = wide ? GradientsB : NarrowB;
        var file = Redguard3DcFile.Parse(UvStack(PlaneB, stored, wide), "B.3DC");

        var plane = Assert.Single(file.UvWords.Planes)!;
        Assert.Equal((32, 3, -40, 7), (plane.U1, plane.U2, plane.V1, plane.V2));
        Assert.Equal((Redguard3DcUvStage.Widened, Redguard3DcUvStage.Widened), (plane.UStage, plane.VStage));
        Assert.Equal(3, plane.ReproducedFrames);

        var key = Redguard3DcUvWords.Basis(P(PlaneB[0][0]), P(PlaneB[0][1]), P(PlaneB[0][2]))!.Value;
        Assert.Equal(536870912, key.E1X);
        var window1 = Redguard3DcUvWords.Candidates(key, stored[0].AsSpan(0, 3), !wide, 1);
        Assert.DoesNotContain((32, 3), window1);
        Assert.Contains((32, 3), Redguard3DcUvWords.Candidates(key, stored[0].AsSpan(0, 3), !wide, 8));
    }

    /// <summary>A cancelled widened search produces no words and reports the caller's cancellation token.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Candidates_CanceledSearchProducesNoWords(bool wide)
    {
        var stored = wide ? GradientsB : NarrowB;
        var basis = Redguard3DcUvWords.Basis(P(PlaneB[0][0]), P(PlaneB[0][1]), P(PlaneB[0][2]))!.Value;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = Assert.Throws<OperationCanceledException>(() => Redguard3DcUvWords.Candidates(basis,
            stored[0].AsSpan(0, 3), !wide, Redguard3DcUvWords.WidenedWindow, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    /// <summary>
    ///     Test 9: a plane whose stored gradients match no pair (1, 2, 3, 4, 5, 6 on every frame) gets (0, 0) words at
    ///     stage 4 and the reader's <c>uv-unrecovered</c> Warning; a plane with no basis in any frame (its first two
    ///     corners on one point) likewise. Near miss (design review D10): plane A's neighbor pair u (38, -91), one off,
    ///     reproduces none of its frames, so the search keeps (37, -91).
    /// </summary>
    [Fact]
    public void Recovery_FallsBackWhenNoCandidate()
    {
        int[][] junk = [[1, 2, 3, 4, 5, 6], [1, 2, 3, 4, 5, 6], [1, 2, 3, 4, 5, 6]];
        var bytes = UvStack(PlaneA, junk, wide: true);
        var file = Redguard3DcFile.Parse(bytes, "J.3DC");
        var plane = Assert.Single(file.UvWords.Planes)!;
        Assert.Equal((0, 0, 0, 0), (plane.U1, plane.U2, plane.V1, plane.V2));
        Assert.Equal((Redguard3DcUvStage.Unrecovered, Redguard3DcUvStage.Unrecovered), (plane.UStage, plane.VStage));
        Assert.Equal(1, file.UvWords.UnrecoveredPlanes);
        var document = Redguard3DcModelTestSupport.Read(bytes).Document;
        Assert.Contains(document.Diagnostics, static d => d.Code == Redguard3DcModelDiagnostics.UvUnrecovered);

        (int X, int Y, int Z)[][] flat = [[(7, 7, 7), (7, 7, 7), (9, 9, 9)], [(7, 7, 7), (7, 7, 7), (9, 9, 9)]];
        var degenerate = Redguard3DcFile.Parse(UvStack(flat, [[0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0]], wide: true),
            "D.3DC");
        var none = Assert.Single(degenerate.UvWords.Planes)!;
        Assert.Equal((0, Redguard3DcUvStage.Unrecovered), (none.ValidFrames, none.UStage));
        Assert.Equal(2, degenerate.UvWords.BailPlaneFrames);

        var good = Redguard3DcFile.Parse(UvStack(PlaneA, NarrowA, wide: false), "A.3DC");
        var neighbor = Enumerable.Range(0, 3).Count(f =>
        {
            var basis = Redguard3DcUvWords.Basis(P(PlaneA[f][0]), P(PlaneA[f][1]), P(PlaneA[f][2]))!.Value;
            return Redguard3DcUvWords.Reproduces(Redguard3DcUvWords.Gradient(basis, 38, -91), NarrowA[f].AsSpan(0, 3),
                true);
        });
        Assert.Equal(0, neighbor);
        Assert.Equal((37, -91), (good.UvWords.Planes[0]!.U1, good.UvWords.Planes[0]!.U2));
    }

    /// <summary>
    ///     Python's <c>round(n / d)</c>, which the retail pins were computed with (design review D9): ties go to even
    ///     (5 / 2 = 2, 7 / 2 = 4, -5 / 2 = -2), and a quotient just above a half rounds up (3,000,000,001 / 2,000,000,000).
    /// </summary>
    [Fact]
    public void RoundAsPython_IsTheCorrectlyRoundedDoubleThenHalfToEven()
    {
        Assert.Equal(2, (int)Redguard3DcUvWords.RoundAsPython(5, 2));
        Assert.Equal(4, (int)Redguard3DcUvWords.RoundAsPython(7, 2));
        Assert.Equal(-2, (int)Redguard3DcUvWords.RoundAsPython(-5, 2));
        Assert.Equal(2, (int)Redguard3DcUvWords.RoundAsPython(3_000_000_001L, 2_000_000_000L));
        Assert.Equal(0, (int)Redguard3DcUvWords.RoundAsPython(1, 3));
        Assert.Equal(-1, (int)Redguard3DcUvWords.RoundAsPython(2, -3));
    }

    // ---- R6: the corner UVs.

    /// <summary>
    ///     Test 10: plane A's frame-0 mesh takes corners (16, 32), (37, 5) and (-91, 12) as stored corners 0 to 2, and the
    ///     decomposer accumulates them to u 16, 53, -38 and v 32, 37, 49 (over 16 texels). Near miss: the stale slots
    ///     (1234, 5678) and (-77, 99) the base reader took as corners 1 and 2.
    /// </summary>
    [Fact]
    public void MeshAt_TakesRecoveredCornerUvs()
    {
        var file = Redguard3DcFile.Parse(UvStack(PlaneA, GradientsA, wide: true), "A.3DC");

        var corners = file.MeshAt(0).Planes[0].Points;
        Assert.Equal(new[] { (16, 32), (37, 5), (-91, 12) }, corners.Select(static c => (c.U, c.V)).ToArray());
        Assert.NotEqual((1234, 5678), (corners[1].U, corners[1].V));
        Assert.Equal(new[] { (256, 512), (1234, 5678), (-77, 99) },
            file.StoredMesh.Planes[0].Points.Select(static c => (c.U, c.V)).ToArray());

        var vertices = XnGineMeshDecomposer.Decompose(file.MeshAt(0)).SubMeshes.Single().Vertices;
        Assert.Equal(new[] { (16 / 16f, 32 / 16f), (53 / 16f, 37 / 16f), (-38 / 16f, 49 / 16f) },
            vertices.Select(static v => (v.TexelUv.X, v.TexelUv.Y)).ToArray());
    }

    // ---- C5: the cell index.

    /// <summary>
    ///     Test 11: one cell of two entries on plane starts (plane 0 at 0, plane 1 at 24) decodes: entries (0, 8) and
    ///     (24, 12), the record count 1 the face query reads; a count-0 header keeps the cells and says the query reads
    ///     none. Near miss: an entry at 16, no plane's start, yields no index and the reason, never a refusal of the file.
    /// </summary>
    [Fact]
    public void CellIndex_DecodesAndTiles()
    {
        static Redguard3DcTestStackBuilder Stack(byte[] cells, int count)
        {
            var builder = new Redguard3DcTestStackBuilder { CellIndexBytes = cells, CellIndexCount = count };
            builder.AddPoint(0, 0, 0);
            builder.AddPoint(256, 0, 0);
            builder.AddPoint(0, 0, 256);
            builder.AddPlane(0x0083, [(0, 0, 0), (1, 0, 0)]);
            builder.AddPlane(0x0083, [(0, 0, 0), (1, 0, 0), (2, 0, 0)]);
            builder.AddFrame([(0, 0, 0), (0, 0, 0), (0, 0, 0)]);
            return builder;
        }

        static byte[] Cell(int secondEntry)
        {
            var cell = new byte[Redguard3DcCellIndex.RecordHeaderLength + 2 * Redguard3DcCellIndex.EntryLength];
            BinaryPrimitives.WriteInt32LittleEndian(cell, 1);
            BinaryPrimitives.WriteInt32LittleEndian(cell.AsSpan(4), 2);
            BinaryPrimitives.WriteInt32LittleEndian(cell.AsSpan(8), 3);
            BinaryPrimitives.WriteInt32LittleEndian(cell.AsSpan(12), 0x5000);
            BinaryPrimitives.WriteUInt16LittleEndian(cell.AsSpan(16), 2);
            BinaryPrimitives.WriteInt32LittleEndian(cell.AsSpan(18), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(cell.AsSpan(22), 8);
            BinaryPrimitives.WriteInt32LittleEndian(cell.AsSpan(24), secondEntry);
            BinaryPrimitives.WriteUInt16LittleEndian(cell.AsSpan(28), 12);
            return cell;
        }

        var file = Redguard3DcFile.Parse(Stack(Cell(24), 1).Build(), "C.3DC");
        var index = file.CellIndex!;
        Assert.Equal((1, 30), (index.DeclaredCount, index.Length));
        var cell = Assert.Single(index.Cells);
        Assert.Equal((1, 2, 3, 0x5000), (cell.X, cell.Y, cell.Z, cell.Size));
        Assert.Equal(new[] { new Redguard3DcCellEntry(0, 8), new Redguard3DcCellEntry(24, 12) }, cell.Entries);
        Assert.True(index.IsQueried);
        Assert.Single(file.Tiling().Gaps);

        var unqueried = Redguard3DcFile.Parse(Stack(Cell(24), 0).Build(), "Q.3DC").CellIndex!;
        Assert.False(unqueried.IsQueried);
        Assert.Single(unqueried.Cells);

        var stray = Redguard3DcFile.Parse(Stack(Cell(16), 1).Build(), "S.3DC");
        Assert.Null(stray.CellIndex);
        Assert.Contains("no plane's start", stray.CellIndexReason, StringComparison.Ordinal);
    }
}
