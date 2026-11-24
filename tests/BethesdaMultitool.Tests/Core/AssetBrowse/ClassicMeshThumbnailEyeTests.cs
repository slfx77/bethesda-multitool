// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The classic mesh tile's eye ("best octant", 2026-11-24) on synthetic triangles in the viewer's Z-up frame, wound
///     as the renderer culls them (counter-clockwise front: a face fronts the side its <c>(b - a) x (c - a)</c> points
///     to). Every expected area was worked by hand and checked by
///     <c>TestOutput/foundation-classic-tile-camera-20261124/scripts</c>; an area is the front-facing projected area,
///     <c>n . d / (2 sqrt 3)</c> summed over the faces that front the eye.
/// </summary>
public sealed class ClassicMeshThumbnailEyeTests
{
    private static readonly double Sqrt3 = Math.Sqrt(3);

    /// <summary>
    ///     Battlespire's 1CHAMTEL.3D in small: a regular octagon of circumradius 1 in z = 0, wound clockwise seen from
    ///     +Z, so it fronts -Z. Area 2 sqrt 2; each lower eye sees 2 sqrt 2 / sqrt 3 = 1.63299, each upper eye 0. The
    ///     four lower eyes tie, so the first lower one, (-1, 1, -1), wins. Near miss: keeping the default (an empty tile).
    /// </summary>
    [Fact]
    public void AFlatDiscFacingDownIsSeenFromBelow()
    {
        var eye = new ClassicMeshThumbnailEye();
        var rim = Enumerable.Range(0, 8)
            .Select(k => new Vector3(MathF.Cos(-k * MathF.PI / 4), MathF.Sin(-k * MathF.PI / 4), 0)).ToArray();
        for (var i = 1; i + 1 < rim.Length; i++)
        {
            eye.Add(rim[0], rim[i], rim[i + 1]);
        }

        Assert.Equal(new Vector3(-1, 1, -1), eye.Choose());
        foreach (var candidate in ClassicMeshThumbnailEye.Candidates)
        {
            var expected = candidate.Z < 0 ? 2 * Math.Sqrt(2) / Sqrt3 : 0.0;
            Assert.Equal(expected, eye.FrontArea(candidate), 5);
        }
    }

    /// <summary>
    ///     1CORR12.3D in small, as the viewer holds it: three treads facing down (x in [k, k+1], z = -k, area 2 each),
    ///     three risers facing +X (area 2 each) and per step two side triangles of area 0.5, the one at y = +1 facing -Y
    ///     and the one at y = -1 facing +Y (inward). The default sees one side only, 1.5 / sqrt 3 = 0.86603; (1, +-1, -1)
    ///     see treads, risers and one side, 13.5 / sqrt 3 = 7.79423 (nine times); (-1, +-1, -1) and (1, +-1, 1) 7.5 / sqrt 3.
    ///     The census picks (1, 1, -1) for 1CORR12 in this frame (stored (1, 1, 1), y down), ahead of its tie (1, -1, -1).
    /// </summary>
    [Fact]
    public void AStaircaseWithTreadsFacingDownIsSeenFromBelowAndPlusX()
    {
        var eye = new ClassicMeshThumbnailEye();
        for (var k = 0; k < 3; k++)
        {
            Quad(eye, new(k, -1, -k), new(k, 1, -k), new(k + 1, 1, -k), new(k + 1, -1, -k));
            Quad(eye, new(k + 1, -1, -k - 1), new(k + 1, 1, -k - 1), new(k + 1, 1, -k), new(k + 1, -1, -k));
            eye.Add(new(k, 1, -k), new(k + 1, 1, -k - 1), new(k + 1, 1, -k));
            eye.Add(new(k, -1, -k), new(k + 1, -1, -k), new(k + 1, -1, -k - 1));
        }

        Assert.Equal(new Vector3(1, 1, -1), eye.Choose());
        Assert.Equal(1.5 / Sqrt3, eye.FrontArea(ClassicMeshThumbnailEye.Default), 9);
        Assert.Equal(13.5 / Sqrt3, eye.FrontArea(new Vector3(1, 1, -1)), 9);
        Assert.Equal(13.5 / Sqrt3, eye.FrontArea(new Vector3(1, -1, -1)), 9);
        Assert.Equal(7.5 / Sqrt3, eye.FrontArea(new Vector3(-1, 1, -1)), 9);
        Assert.Equal(7.5 / Sqrt3, eye.FrontArea(new Vector3(1, 1, 1)), 9);
    }

    /// <summary>
    ///     A closed upright box 2 x 1 x 3 with outward faces shows three faces to every octant, (1*3 + 2*3 + 2*1) / sqrt 3
    ///     = 6.35085 each: an eight-way tie, so the default stays. Near miss: a rule that moves any ordinary tile.
    /// </summary>
    [Fact]
    public void AnUprightBoxKeepsTheDefault()
    {
        var eye = new ClassicMeshThumbnailEye();
        Box(eye, Vector3.Zero, new Vector3(2, 1, 3));

        Assert.Equal(ClassicMeshThumbnailEye.Default, eye.Choose());
        foreach (var candidate in ClassicMeshThumbnailEye.Candidates)
        {
            Assert.Equal(11 / Sqrt3, eye.FrontArea(candidate), 9);
        }
    }

    /// <summary>
    ///     Ties: a quad of area 2 facing +Y is seen equally (2 / sqrt 3) by the default and three other eyes, and the
    ///     default stays; facing +X (the default sees nothing) the four x = +1 eyes tie and the upper (1, 1, 1) wins;
    ///     facing -Y the four y = -1 eyes tie and (-1, -1, 1) wins, the first of them in the documented order.
    /// </summary>
    [Fact]
    public void TiesGoToTheDefaultThenTheUpperEyesThenTheDocumentedOrder()
    {
        var facingPlusY = new ClassicMeshThumbnailEye();
        Quad(facingPlusY, new(0, 0, 0), new(0, 0, 1), new(2, 0, 1), new(2, 0, 0));
        var facingPlusX = new ClassicMeshThumbnailEye();
        Quad(facingPlusX, new(0, 0, 0), new(0, 1, 0), new(0, 1, 2), new(0, 0, 2));
        var facingMinusY = new ClassicMeshThumbnailEye();
        Quad(facingMinusY, new(0, 0, 0), new(2, 0, 0), new(2, 0, 1), new(0, 0, 1));

        Assert.Equal(2 / Sqrt3, facingPlusY.FrontArea(ClassicMeshThumbnailEye.Default), 9);
        Assert.Equal(ClassicMeshThumbnailEye.Default, facingPlusY.Choose());
        Assert.Equal(new Vector3(1, 1, 1), facingPlusX.Choose());
        Assert.Equal(new Vector3(-1, -1, 1), facingMinusY.Choose());
    }

    /// <summary>
    ///     The factor: a quad facing +X of area 3, one facing -X of area 2 and one facing +Z of area 1 give the default
    ///     3 / sqrt 3 and (1, 1, 1) 4 / sqrt 3, under twice, so the default stays; -X of area 1 against +X of area 2 is
    ///     exactly twice, so (1, 1, 1) is taken ("at least twice").
    /// </summary>
    [Fact]
    public void AnotherEyeMustShowAtLeastTwiceTheDefault()
    {
        var underTwice = new ClassicMeshThumbnailEye();
        Quad(underTwice, new(1, 0, 0), new(1, 1, 0), new(1, 1, 3), new(1, 0, 3));
        Quad(underTwice, new(0, 0, 0), new(0, 0, 2), new(0, 1, 2), new(0, 1, 0));
        Quad(underTwice, new(0, 0, 5), new(1, 0, 5), new(1, 1, 5), new(0, 1, 5));
        var exactlyTwice = new ClassicMeshThumbnailEye();
        Quad(exactlyTwice, new(0, 0, 0), new(0, 0, 1), new(0, 1, 1), new(0, 1, 0));
        Quad(exactlyTwice, new(1, 0, 0), new(1, 1, 0), new(1, 1, 2), new(1, 0, 2));

        Assert.Equal(3 / Sqrt3, underTwice.FrontArea(ClassicMeshThumbnailEye.Default), 9);
        Assert.Equal(4 / Sqrt3, underTwice.FrontArea(new Vector3(1, 1, 1)), 9);
        Assert.Equal(ClassicMeshThumbnailEye.Default, underTwice.Choose());
        Assert.Equal(new Vector3(1, 1, 1), exactlyTwice.Choose());
    }

    /// <summary>
    ///     Nothing, a collinear triangle, a repeated corner and a non-finite corner add no area, and the default stays; a
    ///     non-finite triangle beside real ones does not poison them. Near miss: NaN sums that fail every comparison.
    /// </summary>
    [Fact]
    public void AnEmptyOrDegenerateMeshKeepsTheDefault()
    {
        var empty = new ClassicMeshThumbnailEye();
        var degenerate = new ClassicMeshThumbnailEye();
        degenerate.Add(new(0, 0, 0), new(1, 1, 1), new(2, 2, 2));
        degenerate.Add(new(0, 0, 0), new(0, 0, 0), new(1, 0, 0));
        degenerate.Add(new(float.NaN, 0, 0), new(1, 0, 0), new(0, 1, 0));
        var poisoned = new ClassicMeshThumbnailEye();
        poisoned.Add(new(float.PositiveInfinity, 0, 0), new(1, 0, 0), new(0, 0, 1));
        Quad(poisoned, new(0, 0, 0), new(0, 1, 0), new(1, 1, 0), new(1, 0, 0));

        Assert.Equal(ClassicMeshThumbnailEye.Default, empty.Choose());
        Assert.Equal(ClassicMeshThumbnailEye.Default, degenerate.Choose());
        foreach (var candidate in ClassicMeshThumbnailEye.Candidates)
        {
            Assert.Equal(0.0, empty.FrontArea(candidate));
            Assert.Equal(0.0, degenerate.FrontArea(candidate));
        }

        Assert.Equal(new Vector3(-1, 1, -1), poisoned.Choose());
        Assert.Throws<ArgumentOutOfRangeException>(() => empty.FrontArea(Vector3.UnitZ));
    }

    /// <summary>
    ///     A scene: a part's node world transform carries its triangles (an upward square under an exact half turn about
    ///     X faces down), only the rest parts count, and a scene with no parts keeps the default.
    /// </summary>
    [Fact]
    public void ASceneIsReadInItsWorldTransformAndRestParts()
    {
        var turned = new BethesdaViewerScene("turned", BethesdaViewerScenePurpose.ClassicMesh);
        var halfTurnAboutX = new Matrix4x4(1, 0, 0, 0, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1);
        var node = turned.AddNode("mesh", BethesdaViewerScene.RootNodeIndex, halfTurnAboutX, halfTurnAboutX,
            BethesdaViewerNodeRole.Attachment);
        turned.MeshParts.Add(Part("up", node, UpwardSquare(1)));

        var framed = new BethesdaViewerScene("framed", BethesdaViewerScenePurpose.ClassicMesh);
        framed.MeshParts.Add(Part("rest", BethesdaViewerScene.RootNodeIndex, UpwardSquare(1)));
        framed.MeshParts.Add(Part("frame", BethesdaViewerScene.RootNodeIndex, DownwardSquare(10)));
        framed.RestMeshPartCount = 1;

        Assert.Equal(new Vector3(-1, 1, -1), ClassicMeshThumbnailEye.For(turned));
        Assert.Equal(ClassicMeshThumbnailEye.Default, ClassicMeshThumbnailEye.For(framed));
        Assert.Equal(ClassicMeshThumbnailEye.Default,
            ClassicMeshThumbnailEye.For(new BethesdaViewerScene("empty", BethesdaViewerScenePurpose.ClassicMesh)));
    }

    /// <summary>The eight diagonals, each once, the default first and every upper eye before every lower one.</summary>
    [Fact]
    public void TheCandidatesAreTheEightDiagonalsInTieOrder()
    {
        var candidates = ClassicMeshThumbnailEye.Candidates;

        Assert.Equal(8, candidates.Distinct().Count());
        Assert.All(candidates, c => Assert.True(MathF.Abs(c.X) == 1 && MathF.Abs(c.Y) == 1 && MathF.Abs(c.Z) == 1));
        Assert.Equal(new Vector3(-1, 1, 1), candidates[0]);
        Assert.Equal(ClassicMeshThumbnailEye.Default, candidates[0]);
        Assert.All(candidates.Take(4), c => Assert.Equal(1f, c.Z));
        Assert.All(candidates.Skip(4), c => Assert.Equal(-1f, c.Z));
    }

    private static void Quad(ClassicMeshThumbnailEye eye, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        eye.Add(a, b, c);
        eye.Add(a, c, d);
    }

    /// <summary>An axis-aligned box whose six faces front outward.</summary>
    private static void Box(ClassicMeshThumbnailEye eye, Vector3 min, Vector3 max)
    {
        float x0 = min.X, y0 = min.Y, z0 = min.Z, x1 = max.X, y1 = max.Y, z1 = max.Z;
        Quad(eye, new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0));
        Quad(eye, new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1));
        Quad(eye, new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1));
        Quad(eye, new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0));
        Quad(eye, new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0));
        Quad(eye, new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1));
    }

    /// <summary>A square of side <paramref name="side" /> in z = 0 fronting +Z (counter-clockwise seen from above).</summary>
    private static RenderableSubmesh UpwardSquare(float side) => new()
    {
        Positions = [0, 0, 0, side, 0, 0, side, side, 0, 0, side, 0],
        Triangles = [0, 1, 2, 0, 2, 3]
    };

    /// <summary>The same square fronting -Z.</summary>
    private static RenderableSubmesh DownwardSquare(float side) => new()
    {
        Positions = [0, 0, 0, side, 0, 0, side, side, 0, 0, side, 0],
        Triangles = [0, 2, 1, 0, 3, 2]
    };

    private static BethesdaViewerMeshPart Part(string name, int node, RenderableSubmesh submesh) => new()
    {
        Name = name,
        NodeIndex = node,
        Submesh = submesh
    };
}
