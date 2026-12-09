using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The scene documents of the synthetic application directory (<see cref="ShadowkeyWorldTestData" />): the player start
///     row and the grid rule's fallbacks, the game's eye, the frame and units, the absence of a document collision, the
///     motion options, the bounds, the instances, and the geometry's and a placement's descriptions.
/// </summary>
public sealed class ShadowkeyWorldSceneTests
{
    /// <summary>The game's standing eye above the feet (world+0x1A, R12).</summary>
    private const float EyeHeight = 650f;

    /// <summary>BMT's former eye, Shared's 1.6 m default at the reader's units (the near miss).</summary>
    private const float FormerEyeHeight = 819.30237f;

    /// <summary>
    ///     alpha opens at its LAST entity-id-1 row, row 7 (InitLevel's loop continues, so the last wins; near miss: row 6's
    ///     yaw 0 would face (0, 1, 0)): feet (640, 384, 0), eye 650 above (near miss 819.30237), facing (sin a, cos a, 0) for
    ///     a = 2 pi 25600 / 65536, (0.6344, -0.7730, 0) (review D-4: each scored rival, (-sin, -cos), (cos, sin) and
    ///     (sin, -cos), is another direction at this angle).
    /// </summary>
    [Fact]
    public async Task Alpha_OpensAtItsLastStartRow_WithTheGamesEyeAndYaw()
    {
        var scene = await AlphaSceneAsync();
        var a = Math.Tau * ShadowkeyWorldTestData.StartYaw / 65536;

        Assert.Equal(ShadowkeyStartKind.EntityRecord, scene.Start.Kind);
        Assert.Equal(7, scene.Start.EntityRow);
        Assert.Equal(new[] { 6 }, scene.Start.SupersededRows);
        Assert.True(scene.Start.ClearsEye);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(640, 384, EyeHeight), pose.Position);
        Assert.NotEqual(FormerEyeHeight, pose.Position.Z);
        Assert.Equal(0.6344, pose.Forward.X, 3);
        Assert.Equal(-0.7730, pose.Forward.Y, 3);
        Assert.Equal(0.0, pose.Forward.Z, 6);
        Assert.NotEqual(Vector3.UnitY, pose.Forward);
        Assert.NotEqual(-Math.Sin(a), pose.Forward.X, 3);
        Assert.NotEqual(Math.Cos(a), pose.Forward.X, 3);
        Assert.NotEqual(-Math.Cos(a), pose.Forward.Y, 3);
        Assert.Contains(".ent row 7", scene.Start.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A zone with no entity-id-1 row keeps the grid rule (no retail zone): every ceiling too low gives the nearest open
    ///     cell to the center (row-major ties: (0, 0) of a 2 x 2 grid) and ClearsEye false; every cell blocked gives the
    ///     grid's center.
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
        Assert.Equal(ShadowkeyStartKind.GridFallback, lowStart.Kind);
        Assert.Contains("no open cell's ceiling clears the eye", lowStart.Describe(), StringComparison.Ordinal);
        Assert.Equal((1, 1, false), (blockedStart.Column, blockedStart.Row, blockedStart.ClearsEye));
    }

    /// <summary>
    ///     The scene's frame is the zone reader's (+Z up, its 1/512 m Assumed units), with no document collision (the
    ///     presenter walks the shown geometry) and the game's eye in its motion options (650 within float32 rounding; near
    ///     miss: no options, Shared's 819.3); its bounds are the grid, the open cells' heights (0 to 0x500) and the
    ///     placements (row 4 at (-512, 2000)), widened by 8,192 on every side.
    /// </summary>
    [Fact]
    public async Task Alpha_HasTheReadersFrame_NoCollision_TheGamesEye_AndPlacementBounds()
    {
        var scene = await AlphaSceneAsync();
        var document = scene.Document;

        Assert.Equal(Vector3.UnitZ, document.WorldUp);
        Assert.Equal(Vector3.UnitZ, document.MapPlaneNormal);
        Assert.Same(ShadowkeyModelUnits.Units, document.Units);
        Assert.Null(document.Collision);
        Assert.NotNull(document.MotionOptions);
        Assert.InRange(document.MotionOptions.EyeHeight, EyeHeight - 1e-3f, EyeHeight + 1e-3f);
        Assert.False(document.CanWalk);
        Assert.Equal(new Vector3(-8_704, -8_192, -8_192), document.Bounds.Minimum);
        Assert.Equal(new Vector3(9_216, 10_192, 9_472), document.Bounds.Maximum);
    }

    /// <summary>
    ///     The geometry element is described with its grid file, how its tiles are drawn (textured as 6r51.app draws them,
    ///     the light per triangle), its light and faces (the game's eye read, review D-6), its placements (5 separate
    ///     instances, 2 start rows, row 3 not drawn), the placement mirror, the walk and the start; a placed row's instance
    ///     (the door, row 1) is described as its marker is, with its script state; a trigger marker's identity has no scene
    ///     element. Control: the retired "unresolved" texturing text and the "+0x224 is not read" faces text are gone.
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
        Assert.Contains("camera +0x224, is the feet plus 650", ShadowkeyWorldInspection.Faces, StringComparison.Ordinal);
        Assert.DoesNotContain("is not read", ShadowkeyWorldInspection.Faces, StringComparison.Ordinal);
        Assert.Contains(Property("Placements",
            "5 placements are separate instances (click one to inspect it); 2 entity-id-1 rows are the player start, " +
            "not entities; 1 other rows are not drawn (unresolved or uncreated) and stay native rows"), details.Properties);
        Assert.Contains(Property("Placement mirror", ShadowkeyWorldInspection.PlacementMirror), details.Properties);
        Assert.Contains(Property("Walk", ShadowkeyWorldInspection.Walk), details.Properties);
        Assert.Contains(Property("Element ID", "0x4000000000000000"), details.Properties);

        var door = presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1));
        Assert.NotNull(door);
        // The 3D title is the 2D label (near miss: the in-game name alone, the title's former rule kept apart).
        Assert.Equal("Cell Door (door)", door.DisplayName);
        Assert.Contains(Property("Category", ShadowkeyWorldInspection.PlacementCategory), door.Properties);
        Assert.Contains(Property("Definition record", "SDEF 0x790000C8 (Entity0200)"), door.Properties);
        Assert.Contains(Property("Script loaded", "yes, from door.s"), door.Properties);
        Assert.Contains(Property("In-game name", "\"Cell Door\", id 16 (SetName, StringTable.eng)"), door.Properties);
        Assert.Contains(Property("Skin", "1 (SetSkin)"), door.Properties);
        Assert.Contains(Property("Frame", "1 (Init PlayAnimation(1))"), door.Properties);
        Assert.Contains(Property("3D model", "shadowkey/slot/1/skin/1/frame/1"), door.Properties);
        Assert.Contains(door.Properties, static p => p.Key == "Init notes" &&
                                                     p.Value.Contains("SetIdleAnimation(0)", StringComparison.Ordinal));
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 3)));
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 7)));
        Assert.Null(presentation.DescribeElement(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, 0)));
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
