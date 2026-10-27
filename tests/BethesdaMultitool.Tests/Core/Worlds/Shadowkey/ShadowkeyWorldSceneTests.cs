using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The scene documents of the synthetic application directory (<see cref="ShadowkeyWorldTestData" />): the start rule
///     and its fallbacks, the eye, the frame and units, the absence of a document collision and of motion options, the
///     bounds, and the geometry's description.
/// </summary>
public sealed class ShadowkeyWorldSceneTests
{
    /// <summary>
    ///     The eye Shared derives for the reader's units (1/512 m Assumed): 112 x float32(512 x 1.8288 / 128), computed in
    ///     Python as float32 (<c>retail_pins.py</c>); about 1.6 m, 3.2 tiles.
    /// </summary>
    private const float EyeHeight = 819.30237f;

    /// <summary>
    ///     alpha opens at cell (2, 1): the nearest open cells to the grid's center (1.5, 1) are (1, 1) and (2, 1), and (1, 1)
    ///     is the low room whose 2-tile ceiling does not clear the eye, which the rule without the clearance would pick. The
    ///     eye stands an eye height above the cell's floor (0) at its center, document (640, 384), facing the map's top
    ///     (document +Y) with +Z up.
    /// </summary>
    [Fact]
    public async Task Alpha_OpensAtTheNearestCellWhoseCeilingClearsTheEye()
    {
        var scene = await AlphaSceneAsync();

        Assert.Equal((2, 1, true), (scene.Start.Column, scene.Start.Row, scene.Start.ClearsEye));
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(640f, pose.Position.X);
        Assert.Equal(384f, pose.Position.Y);
        Assert.InRange(pose.Position.Z, EyeHeight - 0.01f, EyeHeight + 0.01f);
        Assert.Equal(Vector3.UnitY, pose.Forward);
        Assert.Contains("cell 2, 1", scene.Start.Describe(), StringComparison.Ordinal);
        Assert.Contains("no start is read from the zone", scene.Start.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The rule's fallbacks on built grids: with every ceiling too low, the nearest open cell to the center (row-major
    ///     ties: (0, 0) of a 2 x 2 grid) and ClearsEye false; with every cell blocked, the grid's center.
    /// </summary>
    [Fact]
    public void Start_FallsBackToTheNearestOpenCell_ThenToTheCenter()
    {
        var low = Grid(new ShadowkeyTestBuilder.Zone { Width = 2, Height = 2, Prototypes = [ShadowkeyWorldTestData.Low] });
        var blocked = Grid(new ShadowkeyTestBuilder.Zone
        {
            Width = 2,
            Height = 2,
            Prototypes = [ShadowkeyWorldTestData.Solid],
            Cells = [(ShadowkeyMapCell.BlockedFlag, 0), (ShadowkeyMapCell.BlockedFlag, 0),
                (ShadowkeyMapCell.BlockedFlag, 0), (ShadowkeyMapCell.BlockedFlag, 0)]
        });

        var lowStart = ShadowkeyWorldSceneBuilder.Start(low.Map, low.Prototypes, EyeHeight);
        var blockedStart = ShadowkeyWorldSceneBuilder.Start(blocked.Map, blocked.Prototypes, EyeHeight);

        Assert.Equal((0, 0, false), (lowStart.Column, lowStart.Row, lowStart.ClearsEye));
        Assert.Contains("no open cell's ceiling clears the eye", lowStart.Describe(), StringComparison.Ordinal);
        Assert.Equal((1, 1, false), (blockedStart.Column, blockedStart.Row, blockedStart.ClearsEye));
    }

    /// <summary>
    ///     The scene's frame is the zone reader's (+Z up, its 1/512 m Assumed units), with no document collision (the
    ///     presenter walks the shown geometry) and no motion options; its bounds are the grid, the open cells' heights (0 to
    ///     0x500) and the placements (row 4 at (-512, 2000)), widened by 8,192 on every side.
    /// </summary>
    [Fact]
    public async Task Alpha_HasTheReadersFrame_NoCollision_AndPlacementBounds()
    {
        var scene = await AlphaSceneAsync();
        var document = scene.Document;

        Assert.Equal(Vector3.UnitZ, document.WorldUp);
        Assert.Equal(Vector3.UnitZ, document.MapPlaneNormal);
        Assert.Same(ShadowkeyModelUnits.Units, document.Units);
        Assert.Null(document.Collision);
        Assert.Null(document.MotionOptions);
        Assert.False(document.CanWalk);
        Assert.Equal(new Vector3(-8_704, -8_192, -8_192), document.Bounds.Minimum);
        Assert.Equal(new Vector3(9_216, 10_192, 9_472), document.Bounds.Maximum);
    }

    /// <summary>
    ///     The geometry element is described with its grid file, how its tiles are drawn (textured as 6r51.app draws them,
    ///     the light per triangle), its light and faces, its resident placements (5 of 6: row 3's id is not in
    ///     entities.txt), the unsettled placement mirror, the walk on shown geometry and the start; a map marker's identity
    ///     has no scene element. Control: the retired "unresolved" texturing text is gone.
    /// </summary>
    [Fact]
    public async Task TheGeometry_SaysWhatIsNotEstablished()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var presentation = ShadowkeyWorldInspection.ScenePresentation(entry, scene);

        var details = presentation.DescribeElement!(ShadowkeyWorldLegend.GeometryElement);

        Assert.NotNull(details);
        Assert.Equal("Alpha", details.DisplayName);
        Assert.Contains(Property("Zone file", "alpha.zmp"), details.Properties);
        Assert.Contains(Property("Tiles", ShadowkeyWorldInspection.TileTexturing), details.Properties);
        Assert.Contains("6r51.app", ShadowkeyWorldInspection.TileTexturing, StringComparison.Ordinal);
        Assert.DoesNotContain("unresolved", ShadowkeyWorldInspection.TileTexturing, StringComparison.Ordinal);
        Assert.Contains(Property("Light", ShadowkeyWorldInspection.Light), details.Properties);
        Assert.Contains(Property("Faces", ShadowkeyWorldInspection.Faces), details.Properties);
        Assert.Contains("camera +0x224", ShadowkeyWorldInspection.Faces, StringComparison.Ordinal);
        Assert.Contains(Property("Placements",
            "5 of 6 resolve to a model the zone loads; the rest stay native rows"), details.Properties);
        Assert.Contains(Property("Placement mirror", ShadowkeyWorldInspection.PlacementMirror), details.Properties);
        Assert.Contains(Property("Walk", ShadowkeyWorldInspection.Walk), details.Properties);
        Assert.Contains(Property("Element ID", "0x4000000000000000"), details.Properties);
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1)));
    }

    private static async Task<ShadowkeyWorldSceneResult> AlphaSceneAsync()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        return scene;
    }

    /// <summary>A built zone's grid and prototypes, parsed by the readers the adapter uses.</summary>
    private static (ShadowkeyZoneMap Map, ShadowkeyCellPrototypes Prototypes) Grid(ShadowkeyTestBuilder.Zone zone)
    {
        var files = zone.Build();
        var map = ShadowkeyZoneMap.Parse(ShadowkeyCompressedFile.Inflate(files["testzone.zmp"], "testzone.zmp"),
            "testzone.zmp");
        var prototypes = ShadowkeyCellPrototypes.Parse(
            ShadowkeyCompressedFile.Inflate(files["testzone.zcp"], "testzone.zcp"), "testzone.zcp");
        return (map, prototypes);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
