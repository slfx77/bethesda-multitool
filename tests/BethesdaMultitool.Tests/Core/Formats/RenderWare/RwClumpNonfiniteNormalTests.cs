using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.RenderWare;

/// <summary>
///     The clump reader's normal policy (<see cref="RwClumpNormalPolicy" />): the strict reader refuses a nonfinite normal;
///     <see cref="RwClumpNormalPolicy.AllowNonfinite" /> keeps it as stored and names the geometry in the diagnostics, and
///     every other check stays strict. Retail: Hub_1's effect clump (2006-11-21 to 2007-2-1), an unlit geometry carrying 5
///     NaN normals, is the one placed clump of the six builds the strict reader refuses (measured 2026-10-19).
/// </summary>
public sealed class RwClumpNonfiniteNormalTests
{
    /// <summary>The strict reader (both entry points) refuses the clump with its existing reason.</summary>
    [Fact]
    public void StrictReader_RefusesANonfiniteNormal()
    {
        var bytes = ClumpWith(normal: new Vector3(float.NaN, 0, 0));

        var clump = RwClumpReader.TryRead(bytes, out var error);
        var explicitStrict = RwClumpReader.TryRead(bytes, RwClumpNormalPolicy.RequireFinite, out var strictError);

        Assert.Null(clump);
        Assert.Equal("Nonfinite geometry normal.", error);
        Assert.Null(explicitStrict);
        Assert.Equal(error, strictError);
    }

    /// <summary>The allowing policy keeps the stored value and names the geometry and its nonfinite normals.</summary>
    [Fact]
    public void AllowNonfinite_KeepsTheNormalAndNamesIt()
    {
        var bytes = ClumpWith(normal: new Vector3(float.NaN, 0, 0));

        var clump = RwClumpReader.TryRead(bytes, RwClumpNormalPolicy.AllowNonfinite, out var error);

        Assert.Null(error);
        Assert.NotNull(clump);
        var normals = clump.Geometries[0].Geometry.Normals;
        Assert.NotNull(normals);
        Assert.True(float.IsNaN(normals[2].X));
        Assert.Equal(Vector3.UnitY, normals[0]);
        var diagnostic = Assert.Single(clump.Diagnostics, static candidate => candidate.ChunkType == RwChunk.Geometry);
        Assert.Equal("geometry[0]", diagnostic.Scope);
        Assert.Equal("1 of 4 normals carry a nonfinite component; kept as stored.", diagnostic.Reason);
    }

    /// <summary>Only normals are relaxed: a nonfinite position is still refused.</summary>
    [Fact]
    public void AllowNonfinite_StillRefusesANonfinitePosition()
    {
        var bytes = ClumpWith(position: new Vector3(float.PositiveInfinity, 0, 0));

        var clump = RwClumpReader.TryRead(bytes, RwClumpNormalPolicy.AllowNonfinite, out var error);

        Assert.Null(clump);
        Assert.Equal("Nonfinite geometry position.", error);
    }

    /// <summary>A clump with finite normals reads the same under both policies, with the same diagnostics.</summary>
    [Fact]
    public void FiniteNormals_ReadAlikeUnderBothPolicies()
    {
        var bytes = OblivionPspPlacedObjectsTestData.CrateClump();

        var strict = RwClumpReader.TryRead(bytes, out _);
        var allowing = RwClumpReader.TryRead(bytes, RwClumpNormalPolicy.AllowNonfinite, out _);

        Assert.NotNull(strict);
        Assert.NotNull(allowing);
        Assert.Equal(strict.Diagnostics, allowing.Diagnostics);
        Assert.Equal(strict.Geometries[0].Geometry.Normals, allowing.Geometries[0].Geometry.Normals);
    }

    /// <summary>An undefined policy is a caller error.</summary>
    [Fact]
    public void UndefinedPolicy_Throws()
    {
        var bytes = OblivionPspPlacedObjectsTestData.CrateClump();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RwClumpReader.TryRead(bytes, (RwClumpNormalPolicy)7, out _));
    }

    private static byte[] ClumpWith(Vector3? position = null, Vector3? normal = null)
    {
        var positions = OblivionPspPlacedObjectsTestData.QuadCorners.ToArray();
        var normals = OblivionPspPlacedObjectsTestData.UpNormals.ToArray();
        positions[2] = position ?? positions[2];
        normals[2] = normal ?? normals[2];
        var geometry = OblivionPspPlacedObjectsTestData.Geometry(OblivionPspPlacedObjectsTestData.QuadFlags, positions,
            normals, OblivionPspPlacedObjectsTestData.ClumpMaterial(0xFFFFFFFF, null));
        return OblivionPspPlacedObjectsTestData.Clump([new(Matrix4x4.Identity, -1)], [geometry],
            [new OblivionPspPlacedObjectsTestData.Atom(0, 0, [])]);
    }
}
