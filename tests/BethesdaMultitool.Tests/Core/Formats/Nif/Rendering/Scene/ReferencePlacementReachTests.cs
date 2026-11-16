using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The drawn cull's non-frustum rule as one function, and the census envelope's superset property over it
///     (FO76-REFS-MOTION C.3): per-axis terms take S, straight-line terms take 1.41422 x S.
/// </summary>
public sealed class ReferencePlacementReachTests
{
    private const float Cell = 4096f;
    private const float Margin = 512f; // FrustumCullMargin and the drawn cull's drift slack (CullPositionSlack)
    private const float SmallPropLodRadius = 96f;
    private const float SmallPropFraction = 0.6f;
    private static readonly Dictionary<uint, float> NoResolvedRadii = [];
    private static readonly GrassDistanceEnvelope NoGrass = new(0f, 0f);
    private static readonly GrassDistanceEnvelope NewVegasGrass =
        GrassScatterProfile.ForGame(BethesdaGame.FalloutNewVegas).DistanceEnvelope;
    private static readonly int[] OffsetSteps = [-2, -1, 0, 1, 2];
    private static readonly float[] DriftSteps = [-511f, 0f, 511f];
    private static readonly Vector2[] Diagonals =
    [
        Vector2.Normalize(new Vector2(1, 1)),
        Vector2.Normalize(new Vector2(-1, 1)),
        Vector2.Normalize(new Vector2(1, -1)),
        Vector2.Normalize(new Vector2(-1, -1))
    ];

    /// <summary>Square per axis: in at R + 1 cell + r + 512 + axisSlack, out one unit beyond; a circle fails.</summary>
    [Fact]
    public void SquareReachPerAxisAdmitsTheEdgeAndTheCorner()
    {
        const float radius = 2 * Cell;
        const float edge = radius + Cell + 100f + Margin + 1000f; // 13,900

        Assert.False(Outside(Placement(edge, 0f, 100f), 0f, 0f, radius, 1000f, 0f, NoGrass, false, 0f));
        Assert.True(Outside(Placement(edge + 1f, 0f, 100f), 0f, 0f, radius, 1000f, 0f, NoGrass, false, 0f));
        Assert.True(Outside(Placement(0f, -edge - 1f, 100f), 0f, 0f, radius, 1000f, 0f, NoGrass, false, 0f));
        // The corner lies 19,658 units away: a circular reach would drop it.
        Assert.False(Outside(Placement(edge, -edge, 100f), 0f, 0f, radius, 1000f, 0f, NoGrass, false, 0f));
    }

    /// <summary>A resolved local radius replaces the OBND sphere and scales by the basis X length.</summary>
    [Fact]
    public void ResolvedRadiusReplacesTheBoundsSphereAndScales()
    {
        var reference = new RenderableReference(
            1,
            Matrix4x4.CreateScale(2f) * Matrix4x4.CreateTranslation(10f, 20f, 30f),
            "meshes\\resolved.nif",
            new Vector3(5f, 5f, 5f),
            7f,
            42,
            false,
            false,
            false,
            PlacedObjectCategory.Static);
        var resolved = new Dictionary<uint, float> { [42] = 50f };

        ReferencePlacementReach12.ResolveCullSphere(in reference, resolved, out var center, out var radius);
        Assert.Equal(new Vector3(10f, 20f, 30f), center);
        Assert.Equal(100f, radius);

        ReferencePlacementReach12.ResolveCullSphere(in reference, NoResolvedRadii, out center, out radius);
        Assert.Equal(new Vector3(5f, 5f, 5f), center);
        Assert.Equal(7f, radius);
    }

    /// <summary>The grass hard end takes the straight-line slack, never the per-axis one.</summary>
    [Fact]
    public void GrassHardEndUsesTheRadialSlack()
    {
        const float radius = 61 * Cell; // the active radius does not cap New Vegas's 8,000-unit hard end
        var inside = Placement(8_500f, 0f, 10f, isGrass: true);
        var beyond = Placement(8_501f, 0f, 10f, isGrass: true);

        Assert.False(Outside(inside, 0f, 0f, radius, 0f, 500f, NewVegasGrass, false, 0f));
        Assert.True(Outside(beyond, 0f, 0f, radius, 0f, 500f, NewVegasGrass, false, 0f));
        // With the radial slack at zero the same placement is beyond the hard end, whatever the axis slack.
        Assert.True(Outside(inside, 0f, 0f, radius, 500f, 0f, NewVegasGrass, false, 0f));
    }

    /// <summary>dx and dy are the cull center less the center, for resolved and bounds spheres alike.</summary>
    [Fact]
    public void OffsetsAreTheCullCenterLessTheCenter()
    {
        var reference = new RenderableReference(
            1,
            Matrix4x4.CreateTranslation(10f, 20f, 30f),
            "meshes\\offsets.nif",
            new Vector3(-4f, 9f, 0f),
            7f,
            42,
            false,
            false,
            false,
            PlacedObjectCategory.Static);
        var resolved = new Dictionary<uint, float> { [42] = 1f };

        ReferencePlacementReach12.ResolveCullSphere(in reference, resolved, out var center, out var radius);
        _ = ReferencePlacementReach12.IsOutsideReach(in reference, center, radius, 3f, 4f, Cell, Cell, Margin, 0f,
            0f, in NoGrass, false, SmallPropLodRadius, 0f, out var dx, out var dy);
        Assert.Equal(7f, dx);
        Assert.Equal(16f, dy);

        ReferencePlacementReach12.ResolveCullSphere(in reference, NoResolvedRadii, out center, out radius);
        _ = ReferencePlacementReach12.IsOutsideReach(in reference, center, radius, 3f, 4f, Cell, Cell, Margin, 0f,
            0f, in NoGrass, false, SmallPropLodRadius, 0f, out dx, out dy);
        Assert.Equal(-7f, dx);
        Assert.Equal(5f, dy);
    }

    /// <summary>
    ///     Superset: for every camera within the coverage reach of the census origin (corners included) and every
    ///     establishment point within 511 units of it per axis, each placement the drawn rule admits there (slacks
    ///     512 and 512) is admitted by the census rule at the origin (slacks S and 1.41422 x S): ordinary props at
    ///     the square's corner, New Vegas grass at its hard end and small props at the distance-LOD cutoff, all on
    ///     the diagonals. The second half is the near miss: a census taking S for the straight-line terms loses the
    ///     corner grass (29,722 units from the origin) and the corner small prop.
    /// </summary>
    [Fact]
    public void CensusRuleAdmitsEveryPlacementTheDrawnRuleAdmitsInsideItsCoverage()
    {
        const float radius = 16 * Cell;
        const float slack = 4 * Cell;
        const float reach = slack - (2 * Margin);
        var radialSlack = slack * 1.41422f;
        var drawnCutoff = (radius * SmallPropFraction) + Margin;
        var censusCutoff = (radius * SmallPropFraction) + radialSlack;
        var cornerOffset = radius + Cell + 200f + Margin + Margin;
        var checkedPlacements = 0;

        foreach (var stepX in OffsetSteps)
        {
            foreach (var stepY in OffsetSteps)
            {
                foreach (var driftX in DriftSteps)
                {
                    foreach (var driftY in DriftSteps)
                    {
                        var establishment = new Vector2(
                            (stepX * reach / 2f) + driftX,
                            (stepY * reach / 2f) + driftY);
                        foreach (var diagonal in Diagonals)
                        {
                            var corner = Placement(
                                establishment.X + (MathF.Sign(diagonal.X) * cornerOffset),
                                establishment.Y + (MathF.Sign(diagonal.Y) * cornerOffset),
                                200f);
                            var grass = PlacementAt(establishment + (diagonal * 8_511.9f), 10f, isGrass: true);
                            var smallProp = PlacementAt(establishment + (diagonal * (drawnCutoff - 1f)), 50f);
                            foreach (var placement in new[] { corner, grass, smallProp })
                            {
                                Assert.False(Outside(placement, establishment.X, establishment.Y, radius, Margin,
                                    Margin, NewVegasGrass, true, drawnCutoff * drawnCutoff));
                                Assert.False(Outside(placement, 0f, 0f, radius, slack, radialSlack, NewVegasGrass,
                                    true, censusCutoff * censusCutoff));
                                checkedPlacements++;
                            }
                        }
                    }
                }
            }
        }
        Assert.Equal(5 * 5 * 3 * 3 * 4 * 3, checkedPlacements);

        // Near miss: S instead of 1.41422 x S on the straight-line terms.
        var camera = new Vector2(reach, reach);
        var diagonalOut = Diagonals[0];
        var cornerGrass = PlacementAt(camera + (diagonalOut * 8_000f), 10f, isGrass: true);
        var cornerSmallProp = PlacementAt(camera + (diagonalOut * (drawnCutoff - 1f)), 50f);
        var narrowCutoff = (radius * SmallPropFraction) + slack;
        Assert.False(Outside(cornerGrass, 0f, 0f, radius, slack, radialSlack, NewVegasGrass, true,
            censusCutoff * censusCutoff));
        Assert.True(Outside(cornerGrass, 0f, 0f, radius, slack, slack, NewVegasGrass, true,
            narrowCutoff * narrowCutoff));
        Assert.False(Outside(cornerSmallProp, 0f, 0f, radius, slack, radialSlack, NewVegasGrass, true,
            censusCutoff * censusCutoff));
        Assert.True(Outside(cornerSmallProp, 0f, 0f, radius, slack, slack, NewVegasGrass, true,
            narrowCutoff * narrowCutoff));
    }

    /// <summary>
    ///     C.4 (W.2): the census tested a placement with its stored sphere (radius 100); the drawn cull later sees
    ///     its resolved sphere grown by E. With the camera 10,000 from the origin and the establishment 511.5 further
    ///     (inside the strict 512 pose window), the drawn rule's edge placement stays inside the census iff
    ///     offset + E is at most C: E = 5,360 gives 86,627.5 against the census reach 86,628; E = 5,361 gives 86,628.5,
    ///     outside, which is why such growth must make the census unusable.
    /// </summary>
    [Theory]
    [InlineData(5_360f, false)]
    [InlineData(5_361f, true)]
    public void GrownResolvedBoundsStayInsideTheCensusOnlyWithinTheSpareMargin(float growth, bool censusOutside)
    {
        const float radius = 16 * Cell;
        const float slack = 4 * Cell;
        const float camera = 10_000f;
        const float establishment = camera + 511.5f;
        const float storedRadius = 100f;
        var resolved = new Dictionary<uint, float> { [1] = storedRadius + growth };
        var x = establishment + radius + Cell + storedRadius + growth + Margin + Margin;
        var placement = Placement(x, 0f, storedRadius);

        ReferencePlacementReach12.ResolveCullSphere(in placement, resolved, out var center, out var drawnRadius);
        Assert.False(ReferencePlacementReach12.IsOutsideReach(in placement, center, drawnRadius, establishment, 0f,
            radius, Cell, Margin, Margin, Margin, in NoGrass, false, SmallPropLodRadius, 0f, out _, out _));
        Assert.Equal(censusOutside, Outside(placement, 0f, 0f, radius, slack, slack * 1.41422f, NoGrass, false, 0f));
    }

    private static bool Outside(RenderableReference reference, float centerX, float centerY, float radius,
        float axisSlack, float radialSlack, GrassDistanceEnvelope grass, bool distanceLod, float cutoffSquared)
    {
        ReferencePlacementReach12.ResolveCullSphere(in reference, NoResolvedRadii, out var center, out var cullRadius);
        return ReferencePlacementReach12.IsOutsideReach(in reference, center, cullRadius, centerX, centerY, radius,
            Cell, Margin, axisSlack, radialSlack, in grass, distanceLod, SmallPropLodRadius, cutoffSquared,
            out _, out _);
    }

    private static RenderableReference PlacementAt(Vector2 position, float boundsRadius, bool isGrass = false) =>
        Placement(position.X, position.Y, boundsRadius, isGrass);

    private static RenderableReference Placement(float x, float y, float boundsRadius, bool isGrass = false)
    {
        var position = new Vector3(x, y, 0f);
        return new RenderableReference(
            1,
            Matrix4x4.CreateTranslation(position),
            "meshes\\placement.nif",
            position,
            boundsRadius,
            1,
            false,
            false,
            false,
            PlacedObjectCategory.Static,
            IsGrass: isGrass);
    }
}
