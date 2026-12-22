using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     FO76-REFS-MOTION C.7 (W.1): the drawn broadphase admits a bucket whose known resolved bounds may reach the
///     frustum, so it draws what a frustum-off establishment drew; and C.4's world aggregate of the same terms.
///     The frustum is axis aligned with one active plane, x at most 0; the bucket margin is a tolerant live frame's
///     FrustumCullMargin + frustumSlack = 512 + 886.8 = 1,398.8.
/// </summary>
public sealed class ReferencePlacementResolvedBoundsTests
{
    private const float BucketMargin = 1_398.8f;
    private const float Reach = 100_000f;
    private const float Far = 1_000_000f;

    private static readonly ObjectBounds SmallBounds = new()
    {
        X1 = -32,
        Y1 = -32,
        Z1 = -32,
        X2 = 32,
        Y2 = 32,
        Z2 = 32
    };

    /// <summary>
    ///     Discriminator (a): the stored sphere (BoundsCenter at x 3,000, radius 10) is outside, the translation
    ///     (x -100) inside, the resolved radius 5,000. Without the dictionary (the staged package) the bucket is
    ///     rejected; with it the bucket is admitted once and the resolved sphere passes the candidate test.
    /// </summary>
    [Fact]
    public void ResolvedBoundsAdmitABucketTheStoredBoundsReject()
    {
        var placement = Placement(new Vector3(-100f, 0f, 0f), new Vector3(3_000f, 0f, 0f), 10f, meshId: 5);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [5] = 5_000f };

        Assert.Empty(Query(index, null, 0f, null));
        var counters = new ReferencePlacementQueryCounters();
        Assert.Single(Query(index, resolved, 5_000f, counters));
        Assert.Equal(1, counters.ResolvedChecks);
        Assert.Equal(1, counters.ResolvedAdmissions);
        Assert.True(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     Near miss of (a): growing by L x scale alone, without the offset term, rejects a placement whose
    ///     translation sits 3,100 from its BoundsCenter with a resolved radius of only 100 (stored AABB 1,591.2
    ///     beyond the plane, 100 short of it; the true enlargement 100 + 3,090 = 3,190 reaches it).
    /// </summary>
    [Fact]
    public void TheOffsetTermIsPartOfTheEnlargement()
    {
        var placement = Placement(new Vector3(-100f, 0f, 0f), new Vector3(3_000f, 0f, 0f), 10f, meshId: 6);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [6] = 100f };

        Assert.Single(Query(index, resolved, 100f, null));
        Assert.True(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     The reviewer's Case A: an undersized OBND (radius 64) resolved to 3,049, 2,600 beyond the plane. Stored:
    ///     2,536 - 1,398.8 = 1,137.2 beyond, rejected. Resolved: 3,049 + 1,398.8 = 4,447.8 reaches back, so the
    ///     frustum-off establishment drew it; the enlargement 3,049 - 64 = 2,985 admits the bucket now.
    /// </summary>
    [Fact]
    public void CaseAUndersizedBoundsResolvedLargeIsAdmitted()
    {
        var at = new Vector3(2_600f, 0f, 0f);
        var placement = Placement(at, at, 64f, meshId: 7);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [7] = 3_049f };

        Assert.Empty(Query(index, null, 0f, null));
        Assert.Single(Query(index, resolved, 3_049f, null));
        Assert.True(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     Case B: no OBND (the 4,096 fallback sphere) resolved to 8,000, 6,000 beyond the plane. Stored:
    ///     6,000 - 4,096 - 1,398.8 = 505.2 beyond, rejected; enlargement 8,000 - 4,096 = 3,904 admits it.
    /// </summary>
    [Fact]
    public void CaseBFallbackBoundsResolvedLargerIsAdmitted()
    {
        var at = new Vector3(6_000f, 0f, 0f);
        var placement = Placement(at, at, RenderableReference.NoBoundsFallbackRadius, meshId: 8);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [8] = 8_000f };

        Assert.Empty(Query(index, null, 0f, null));
        Assert.Single(Query(index, resolved, 8_000f, null));
        Assert.True(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     Case C: an accurate OBND (center 1,000 along x from the origin, radius 1,002) with the mesh origin at one
    ///     end, resolved radius 2,001. The bucket is admitted exactly as the frustum-off establishment admitted it
    ///     (enlargement 2,001 + 1,000 - 1,002 = 1,999); the geometry lies 1,500 to 3,500 along x, all beyond the
    ///     plane, so admitting it adds a candidate and loses nothing visible either way.
    /// </summary>
    [Fact]
    public void CaseCAccurateBoundsWithAnEndOriginMatchesTheFrustumOffEstablishment()
    {
        var placement = Placement(
            new Vector3(1_500f, 0f, 0f), new Vector3(2_500f, 0f, 0f), 1_002f, meshId: 9);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [9] = 2_001f };

        Assert.Empty(Query(index, null, 0f, null));
        Assert.Single(Query(index, resolved, 2_001f, null));
        Assert.True(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     Discriminator (b): stored and resolved spheres both beyond the plane (10,000 out, radii 64 and 3,049):
    ///     not returned with or without the dictionary, and its sphere test is false. A fallback that turns the
    ///     frustum off for every bucket with a resolved mesh returns it.
    /// </summary>
    [Fact]
    public void BothBoundsOutsideStayRejected()
    {
        var at = new Vector3(10_000f, 0f, 0f);
        var placement = Placement(at, at, 64f, meshId: 10);
        var index = ReferencePlacementSpatialIndex.Build([placement]);
        var resolved = new Dictionary<uint, float> { [10] = 3_049f };

        Assert.Empty(Query(index, null, 0f, null));
        var counters = new ReferencePlacementQueryCounters();
        Assert.Empty(Query(index, resolved, 3_049f, counters));
        Assert.Equal(0, counters.ResolvedAdmissions);
        Assert.False(SphereReachesFrustum(placement, resolved));
    }

    /// <summary>
    ///     FB-6: a radius that is not finite (NaN) skips its mesh group. Case A's mesh beside it keeps its
    ///     enlargement 2,985 and the bucket is admitted with both placements; before the fix MathF.Max carried the
    ///     NaN over the bucket's groups, the stage-2 test failed, and both were rejected. Alone, with the largest
    ///     known radius the renderer keeps finite (0 here), the NaN mesh gets the stored-bounds verdict.
    /// </summary>
    [Fact]
    public void ANonFiniteRadiusSkipsItsGroupWithoutHidingItsBucket()
    {
        var at = new Vector3(2_600f, 0f, 0f);
        var resolvedMesh = Placement(at, at, 64f, meshId: 7);
        var nanMesh = Placement(at, at, 64f, meshId: 12);
        var index = ReferencePlacementSpatialIndex.Build([resolvedMesh, nanMesh]);
        var resolved = new Dictionary<uint, float> { [7] = 3_049f, [12] = float.NaN };

        Assert.Equal(2, Query(index, resolved, 3_049f, null).Count);

        var alone = ReferencePlacementSpatialIndex.Build([nanMesh]);
        Assert.Empty(Query(alone, null, 0f, null));
        Assert.Empty(Query(alone, new Dictionary<uint, float> { [12] = float.NaN }, 0f, null));
    }

    /// <summary>Two placements of one mesh in a bucket give one group with the larger scale; bytes count it.</summary>
    [Fact]
    public void MeshGroupsKeepTheLargestScaleAndCountInTheFootprint()
    {
        var at = new Vector3(10f, 10f, 0f);
        var small = Placement(at, at, 64f, meshId: 11);
        var large = Placement(at, at, 64f, meshId: 11, scale: 3f);
        var index = ReferencePlacementSpatialIndex.Build([small, large]);

        var group = Assert.Single(index.MeshGroups.ToArray());
        Assert.Equal(11u, group.MeshId);
        Assert.Equal(3f, group.MaxScale, 3);
        // The bucket: its bounds, its range, its resolved-bounds terms and its grass terms; then the one group.
        Assert.Equal((2 * 12) + (2 * sizeof(int)) + 16 + 24 + 12, index.EstimatedBytes);
    }

    /// <summary>C.4's world aggregate is merged when QueryPlacementCandidates installs a cell's index.</summary>
    [Fact]
    public void WorldAggregateGivesTheEnlargementBoundOfAnInstalledMesh()
    {
        var cache = new WorldRenderCache();
        var cell = new CellRecord
        {
            FormId = 0x1234,
            GridX = 0,
            GridY = 0,
            PlacedObjects =
            [
                new PlacedReference
                {
                    FormId = 0x2000,
                    BaseFormId = 0x3000,
                    ModelPath = @"meshes\clutter\testcrate01.nif",
                    X = 100f,
                    Y = 100f,
                    Z = 0f,
                    Scale = 1f,
                    Bounds = SmallBounds
                }
            ]
        };
        var results = new List<RenderableReference>();
        cache.QueryPlacementCandidates(cell, 0f, 0f, Reach, null, 0f, results);
        var reference = Assert.Single(results);
        var world = reference.WorldMatrix;
        var scale = new Vector3(world.M11, world.M12, world.M13).Length();
        var offset = Vector3.Distance(world.Translation, reference.BoundsCenter) - reference.BoundsRadius;

        Assert.Equal((100f * scale) + MathF.Max(0f, offset),
            cache.ResolvedBoundsEnlargement(reference.MeshId, 100f), 3);
        Assert.Equal(0f, cache.ResolvedBoundsEnlargement(reference.MeshId + 1, 100f));
    }

    private static List<RenderableReference> Query(ReferencePlacementSpatialIndex index,
        Dictionary<uint, float>? resolved, float maxResolved, ReferencePlacementQueryCounters? counters)
    {
        var results = new List<RenderableReference>();
        index.Query(0f, 0f, Reach, PlaneAtXZero(), BucketMargin, results, 0f, resolved, maxResolved, counters);
        return results;
    }

    private static bool SphereReachesFrustum(RenderableReference placement, Dictionary<uint, float> resolved)
    {
        ReferencePlacementReach12.ResolveCullSphere(in placement, resolved, out var center, out var radius);
        return PlaneAtXZero().IntersectsSphere(center, radius + BucketMargin);
    }

    /// <summary>Inside means x at most 0; the other five planes lie a million units out.</summary>
    private static Frustum PlaneAtXZero() => new(
        new Plane(Vector3.UnitX, Far),
        new Plane(-Vector3.UnitX, 0f),
        new Plane(Vector3.UnitY, Far),
        new Plane(-Vector3.UnitY, Far),
        new Plane(Vector3.UnitZ, Far),
        new Plane(-Vector3.UnitZ, Far));

    private static RenderableReference Placement(Vector3 translation, Vector3 boundsCenter, float boundsRadius,
        uint meshId, float scale = 1f) =>
        new(
            meshId,
            Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(translation),
            "meshes\\resolved.nif",
            boundsCenter,
            boundsRadius,
            meshId,
            false,
            false,
            false,
            PlacedObjectCategory.Static);
}
