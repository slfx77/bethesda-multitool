using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Collision;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Walk;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Walk;

/// <summary>
///     A Fallout 4 precombined mesh builds no visual collision soup (design FO4-PRECOMBINE C-02, 3.27, test 40). Its
///     only collision blocks are bhkNPCollisionObject, which BMT lists and does not decode, so without this gate every
///     precombined upload would publish a positions-and-triangles soup (about 13 MB for one dense cell) that no query
///     reads: the walk, the collision overlay and picking resolve the hidden references' own models (SA-5).
/// </summary>
public sealed class WalkCollisionPrecombinedTests
{
    [Theory]
    [InlineData(@"meshes\PreCombined\0000E095_00000000_OC.NIF")]
    [InlineData(@"PreCombined\DLCCoast.esm\00000801_00000000_OC.NIF")]
    [InlineData(@"Meshes/precombined/0000e095_8000abcd_oc.nif")]
    public void PrecombinedPaths_BuildNoVisualCollisionSoup(string path)
    {
        var visualBuilds = 0;

        var entry = CollisionCacheEntry.Create(path, HavokCollisionProvenance.AbsentOrUnsupported, null, null, () =>
        {
            visualBuilds++;
            return TriangleMesh();
        });

        Assert.Equal(0, visualBuilds);
        Assert.Equal(CollisionCacheEntry.ResolvedNone, entry);
        Assert.Equal(128L, entry.ByteSize);
        Assert.False(entry.HasRetainedGeometry);
        Assert.True(WalkCollisionFallbackPolicy.IsPrecombinedModel(path));
        Assert.False(WalkCollisionFallbackPolicy.AllowsVisualMeshFallback(path));
        // The resolve for any placement is the authoritative none, not a miss.
        var resolved = entry.Resolve(path, PlacedObjectCategory.Static);
        Assert.Null(resolved.Mesh);
        Assert.Equal(CollisionMeshSource.None, resolved.Source);
    }

    [Theory]
    [InlineData(@"landscape\rocks\cliffs\CliffVerti_C2.NIF")]
    [InlineData(@"meshes\precombinedart\x.nif")]
    [InlineData(@"meshes\architecture\PreCombined\x.nif")]
    public void OtherPaths_StillBuildTheSoup(string path)
    {
        // Near miss: an ordinary static path builds the soup under the same call, and so does a folder whose name only
        // starts with "precombined" or one that holds a "PreCombined" folder deeper down (the gate is the folder
        // directly under meshes\, not a name start or a segment anywhere).
        var visual = TriangleMesh();
        var visualBuilds = 0;

        var entry = CollisionCacheEntry.Create(path, HavokCollisionProvenance.AbsentOrUnsupported, null, null, () =>
        {
            visualBuilds++;
            return visual;
        });

        Assert.Equal(1, visualBuilds);
        Assert.False(WalkCollisionFallbackPolicy.IsPrecombinedModel(path));
        Assert.Same(visual, entry.VisualFallback.Mesh);
        Assert.Equal(CollisionMeshSource.VisualFallback, entry.Resolve(path, PlacedObjectCategory.Static).Source);
    }

    [Fact]
    public void ObjectBoundsFallback_IsUnchanged()
    {
        // 3.27: no placed object has a precombined model path, so the speculative-bounds gate is left as it was.
        Assert.True(WalkCollisionFallbackPolicy.AllowsObjectBoundsFallback(
            @"meshes\PreCombined\0000E095_00000000_OC.NIF", PlacedObjectCategory.Static));
        Assert.False(WalkCollisionFallbackPolicy.IsPrecombinedModel(null));
        Assert.False(WalkCollisionFallbackPolicy.IsPrecombinedModel("   "));
    }

    private static CollisionMesh TriangleMesh()
    {
        return new CollisionMesh(
            [new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f)],
            [0, 1, 2]);
    }
}
