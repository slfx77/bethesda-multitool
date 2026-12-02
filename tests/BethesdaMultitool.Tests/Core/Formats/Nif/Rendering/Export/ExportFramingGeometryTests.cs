using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     The 3D view's export framing lines: the captured box's 12 edges, plus a gizmo toward the export camera's eye for
///     a PNG render's preview. A cell terrain GLB's preview draws the cell's box alone.
/// </summary>
public sealed class ExportFramingGeometryTests
{
    private static readonly Vector3 Min = new(0f, 0f, -100f);
    private static readonly Vector3 Max = new(4_096f, 8_192f, 900f);

    /// <summary>Twelve edges as endpoint pairs, each joining two corners that differ on exactly one axis.</summary>
    [Fact]
    public void The_box_is_twelve_axis_aligned_edges_between_its_corners()
    {
        var lines = ExportFramingGeometry.Build(Min, Max, eye: null);

        Assert.Equal(24, lines.Length);
        for (var i = 0; i < lines.Length; i += 2)
        {
            var (a, b) = (lines[i], lines[i + 1]);
            Assert.All(new[] { a, b }, IsCorner);
            var differing = (a.X != b.X ? 1 : 0) + (a.Y != b.Y ? 1 : 0) + (a.Z != b.Z ? 1 : 0);
            Assert.Equal(1, differing);
        }

        var edges = Enumerable.Range(0, 12)
            .Select(edge => (lines[edge * 2], lines[(edge * 2) + 1]))
            .Select(pair => Key(pair.Item1) < Key(pair.Item2) ? (pair.Item1, pair.Item2) : (pair.Item2, pair.Item1))
            .ToHashSet();
        Assert.Equal(12, edges.Count);
    }

    /// <summary>The gizmo starts at the box's center and points a quarter of the diagonal toward the eye.</summary>
    [Fact]
    public void The_gizmo_points_from_the_center_toward_the_eye()
    {
        var center = (Min + Max) * 0.5f;
        var eye = center + new Vector3(0f, 0f, 1_000_000f);

        var lines = ExportFramingGeometry.Build(Min, Max, eye);

        Assert.Equal(26, lines.Length);
        Assert.Equal(center, lines[24]);
        var gizmo = lines[25] - lines[24];
        Assert.Equal(0.25f * (Max - Min).Length(), gizmo.Length(), 2);
        Assert.True(gizmo.Z > 0f);
        Assert.Equal(0f, gizmo.X, 3);
        Assert.Equal(0f, gizmo.Y, 3);
    }

    /// <summary>An eye at the box's center gives no direction, so no gizmo.</summary>
    [Fact]
    public void An_eye_at_the_center_draws_no_gizmo()
    {
        Assert.Equal(24, ExportFramingGeometry.Build(Min, Max, (Min + Max) * 0.5f).Length);
    }

    private static void IsCorner(Vector3 point)
    {
        Assert.Contains(point.X, new[] { Min.X, Max.X });
        Assert.Contains(point.Y, new[] { Min.Y, Max.Y });
        Assert.Contains(point.Z, new[] { Min.Z, Max.Z });
    }

    private static int Key(Vector3 corner) =>
        (corner.X == Max.X ? 1 : 0) | (corner.Y == Max.Y ? 2 : 0) | (corner.Z == Max.Z ? 4 : 0);
}
