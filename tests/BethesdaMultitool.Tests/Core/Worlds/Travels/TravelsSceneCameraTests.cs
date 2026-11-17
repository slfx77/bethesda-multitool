using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The camera a Stormhold or Dawnstar scene opens with (<see cref="TravelsSceneCamera" />, TRAVELS-3D D7 and
///     D9): the fitted lens, the turn to the game's middle column, the tilt to its horizon row, the start eye inside
///     the start cell's back edge, the
///     Inspection text and the builder's document.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b>, worked by hand (TRAVELS-3D D9 design 5): the lens is the least-squares fit of
///         f a_k to the game's face widths y_k = 144, 108, 72 and 36 at k = 2 to 5 cells from the back edge, with
///         a_k = 144 / (144 k - 25): sum a y = 143.3310984, sum a a = 0.5361975, f = 267.3103 pixels a cell; the
///         field of view 2 atan(78 / 267.3103) = 2 x 0.2839131 = 0.567826 radians, 32.534 degrees; the turn
///         atan(2 / 267.3103) = 0.0074818 radians, 0.428676 degrees (sin 0.0074817, cos 0.9999720); the slope
///         (78 - horizon) / 267.3103 of the synthetic arts of <see cref="TravelsSceneTestPictures" />: Stormhold
///         (horizon 9 + 139 x 7 / 36 = 36.028) 0.1570169, Dawnstar's dungeon (42.75) 0.1318692, Dawnstar's town
///         (47.116) 0.1155350. The eye stands 72 - 25 = 47 units back from the cell's middle along the unturned
///         facing, at the art's eye height (Stormhold 139 x 29 / 36 = 111.972).
///     </para>
/// </remarks>
public sealed class TravelsSceneCameraTests
{
    private const double StormholdSlope = 0.1570169;

    private const string StormholdCamera =
        "32.5 degrees from top to bottom, a lens of 267.3 pixels a cell fitted from the eye 25 units inside the " +
        "start cell's back edge; the start turned 0.43 degrees left, so the game's faces center on x = 90 of its " +
        "176 view columns, and looking 8.9 degrees down, so the horizon falls on row 36.028 of the game's 156 view " +
        "rows (derived, bmt.travels.matched-camera/2)";

    // The only open cell of the start test's 5 x 5 grid.
    private static readonly (int X, int Y)[] OneCell = [(2, 3)];

    // Map 2's return passage (S2 4.2: five cells from the south edge's middle cell 17) and one side cell.
    private static readonly (int X, int Y)[] ReturnPassage =
        [(17, 30), (17, 31), (17, 32), (17, 33), (17, 34), (16, 30)];

    // The start eyes (X, Z) in cell (2, 3) for facings 1 to 4: the middle (360, 504) moved 47 units back.
    private static readonly Vector2[] Eyes = [new(360, 551), new(313, 504), new(360, 457), new(407, 504)];

    // The level directions (X, Z) of facings 1 to 4, north, east, south and west, each turned left by 0.0074818
    // radians: (x cos + z sin, -x sin + z cos) with sin 0.0074817 and cos 0.9999720, worked by hand (design 5.2).
    private static readonly Vector2[] Levels =
    [
        new(-0.0074817f, -0.9999720f),
        new(0.9999720f, -0.0074817f),
        new(0.0074817f, 0.9999720f),
        new(-0.9999720f, 0.0074817f)
    ];

    // Controls: the facings' directions unturned, and turned RIGHT by the same angle.
    private static readonly Vector2[] Unturned = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    private static readonly Vector2[] TurnedRight =
    [
        new(0.0074817f, -0.9999720f),
        new(0.9999720f, 0.0074817f),
        new(-0.0074817f, 0.9999720f),
        new(-0.9999720f, -0.0074817f)
    ];

    /// <summary>
    ///     The lens is the least-squares fit from the start eye: <see cref="TravelsSceneCamera.FocalPixels" />
    ///     267.3103 (1e-3), over the game's face widths (<see cref="TravelsSceneCamera.GameFaceWidth" />) 180, 144,
    ///     108, 72 and 36 one to five cells ahead, 0 and 6 refused; the floor and ceiling tiles keep their 288
    ///     (<see cref="TravelsSceneLook.FocalPixels" />). Controls that must fail: the same fit with the eye ON the
    ///     back edge, a_k = 1 / k (sum a y = 72 + 36 + 18 + 7.2 = 133.2, sum a a = 0.4636111, f = 287.31), lies
    ///     more than 10 away; the old 288 more than 20 away.
    /// </summary>
    [Fact]
    public void FocalLength_IsTheFitFromTheStartEye()
    {
        Assert.Equal(267.3103, TravelsSceneCamera.FocalPixels, 1e-3);
        Assert.Equal(180, TravelsSceneCamera.GameFaceWidth(1));
        Assert.Equal(144, TravelsSceneCamera.GameFaceWidth(2));
        Assert.Equal(108, TravelsSceneCamera.GameFaceWidth(3));
        Assert.Equal(72, TravelsSceneCamera.GameFaceWidth(4));
        Assert.Equal(36, TravelsSceneCamera.GameFaceWidth(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneCamera.GameFaceWidth(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneCamera.GameFaceWidth(6));
        Assert.Equal(288, TravelsSceneLook.FocalPixels);
        Assert.True(Math.Abs(TravelsSceneCamera.FocalPixels - 287.31) > 10, "the fit with the eye on the back edge");
        Assert.True(Math.Abs(TravelsSceneCamera.FocalPixels - 288) > 20, "the 288-pixel lens");
    }

    /// <summary>
    ///     The field of view is the game's 156 view rows over the fitted length: 2 atan(78 / 267.3103) = 0.567826
    ///     radians (1e-5), 32.534 degrees (1e-2); the clearance is the walk body's 24 plus 1. Controls that must
    ///     fail: the 288-pixel lens's 0.528977 lies more than 0.03 away; Shared's default, pi / 3 = 1.0472, lies
    ///     more than 0.4 away.
    /// </summary>
    [Fact]
    public void FieldOfView_IsTheViewsRowsOverTheFittedLength()
    {
        Assert.Equal(78, TravelsSceneCamera.ViewCenterRow);
        Assert.Equal(25f, TravelsSceneCamera.BackEdgeClearance);
        Assert.Equal(0.567826, TravelsSceneCamera.VerticalFieldOfViewRadians, 1e-5);
        Assert.Equal(32.534, TravelsSceneCamera.VerticalFieldOfViewRadians * 180 / Math.PI, 1e-2);
        Assert.True(Math.Abs(TravelsSceneCamera.VerticalFieldOfViewRadians - 0.528977) > 0.03, "the 288-pixel lens");
        Assert.True(Math.PI / 3 - TravelsSceneCamera.VerticalFieldOfViewRadians > 0.4, "Shared's 60 degrees");
    }

    /// <summary>
    ///     The game's ten 18-pixel columns center its faces on x = 90 of its 176
    ///     (<see cref="TravelsSceneCamera.FaceCenterColumn" />), so the start turns left by atan(2 / 267.3103) =
    ///     0.0074818 radians (1e-6), 0.428676 degrees (1e-4). Controls that must fail: no turn (0) and the 288-pixel
    ///     lens's turn atan(2 / 288) = 0.0069443 each lie more than 5e-4 away.
    /// </summary>
    [Fact]
    public void Turn_CentersTheFacesOnColumn90()
    {
        Assert.Equal(90, TravelsSceneCamera.FaceCenterColumn);
        Assert.Equal(0.0074818, TravelsSceneCamera.TurnRadians, 1e-6);
        Assert.Equal(0.428676, TravelsSceneCamera.TurnRadians * 180 / Math.PI, 1e-4);
        Assert.True(TravelsSceneCamera.TurnRadians > 5e-4, "no turn");
        Assert.True(Math.Abs(TravelsSceneCamera.TurnRadians - 0.0069443) > 5e-4, "the 288-pixel lens's turn");
    }

    /// <summary>
    ///     The tilt's tangent is the art's slope over the fitted length: 0.1570169 for the synthetic Stormhold map 2,
    ///     0.1318692 for Dawnstar's map 2 and 0.1155350 for its town (1e-6 each); the Inspection text of the
    ///     Stormhold art is exactly <see cref="StormholdCamera" />. Controls that must fail: a level camera (slope
    ///     0); the 288-pixel lens's slope 0.1457369 (more than 5e-3 away); the horizon one row lower,
    ///     (78 - 37.027778) / 267.3103 = 0.1532759.
    /// </summary>
    [Fact]
    public void Tilt_BringsTheHorizonToTheGamesRow()
    {
        var stormhold = TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 2);
        var dungeon = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2);
        var town = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 1);

        var slope = Math.Tan(TravelsSceneCamera.Tilt(stormhold));
        Assert.Equal(StormholdSlope, slope, 1e-6);
        Assert.Equal(0.1318692, Math.Tan(TravelsSceneCamera.Tilt(dungeon)), 1e-6);
        Assert.Equal(0.1155350, Math.Tan(TravelsSceneCamera.Tilt(town)), 1e-6);
        Assert.Equal(StormholdCamera, TravelsSceneCamera.Describe(stormhold));
        Assert.True(slope > 0.1, "a level camera");
        Assert.True(Math.Abs(slope - 0.1457369) > 5e-3, "the 288-pixel lens's slope");
        Assert.True(Math.Abs(slope - 0.1532759) > 1e-3, "the horizon one row lower");
    }

    /// <summary>
    ///     A 5 x 5 grid open only at (2, 3), origin zero, the synthetic Stormhold art: for facings 1 to 4 the eye
    ///     stands at (360, 111.972, 551), (313, 111.972, 504), (360, 111.972, 457) and (407, 111.972, 504) (X and
    ///     Z exact, Y within 1e-3: the turn moves no eye), each clear for the walk body; the forward's level part
    ///     is the facing's direction turned left, north (-0.0074817, -0.9999720), east (0.9999720, -0.0074817),
    ///     south (0.0074817, 0.9999720) and west (-0.9999720, 0.0074817), and its slope below level 0.1570169 (1e-6
    ///     each). Controls that must fail: the unturned direction lies 0.0075 away and the direction turned right
    ///     0.015 away (each more than 1e-3); the cell's middle (360, 504) is no expected eye; a clearance of 24
    ///     facing north, (360, 552), puts the rear corners at Z 576, row 4, rock, so the body is not clear; facing
    ///     west, (408, 504), the same at X 432; a facing of 0 is refused.
    /// </summary>
    [Fact]
    public void StartPose_StandsInsideTheBackEdge_TurnedLeftLookingDown()
    {
        var art = TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 2);
        var collision = new TravelsGridCollision(Grid(5, OneCell), Vector3.Zero, 139f);

        for (var facing = 1; facing <= 4; facing++)
        {
            var pose = TravelsSceneCamera.StartPose(Vector3.Zero, new TravelsSceneStart(2, 3, facing, "test"), art);
            var expected = Eyes[facing - 1];
            Assert.Equal(expected.X, pose.Position.X);
            Assert.Equal(111.972, pose.Position.Y, 1e-3);
            Assert.Equal(expected.Y, pose.Position.Z);
            Assert.True(collision.IsClear(pose.Position.X, pose.Position.Z), $"facing {facing}: the body is not clear");
            Assert.NotEqual(new Vector2(360, 504), new Vector2(pose.Position.X, pose.Position.Z));
            var forward = pose.Forward;
            var flat = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
            Assert.Equal(Levels[facing - 1].X, forward.X / flat, 1e-6);
            Assert.Equal(Levels[facing - 1].Y, forward.Z / flat, 1e-6);
            Assert.Equal(StormholdSlope, -forward.Y / flat, 1e-6);
            var level = new Vector2(forward.X / flat, forward.Z / flat);
            Assert.True(Vector2.Distance(Unturned[facing - 1], level) > 1e-3, $"facing {facing}: unturned");
            Assert.True(Vector2.Distance(TurnedRight[facing - 1], level) > 1e-3, $"facing {facing}: turned right");
        }

        Assert.False(collision.IsClear(360, 552));
        Assert.False(collision.IsClear(408, 504));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneCamera.StartPose(Vector3.Zero, new TravelsSceneStart(2, 3, 0, "test"), art));
    }

    /// <summary>
    ///     The builder's document of map 2 of the two-arm graph with the synthetic Stormhold art states the lens
    ///     (<see cref="TravelsSceneCamera.VerticalFieldOfViewRadians" />, 0.567826 within 1e-5) and the game's view
    ///     shape (<see cref="TravelsSceneCamera.PreferredAspectRatio" />, 176 / 156 = 44 / 39 = 1.1282051282051282
    ///     within 1e-15), and starts at the return doorway (17, 34) facing north turned left, at (2520, 111.972,
    ///     -25), its level direction (-0.0074817, -0.9999720), sloping 0.1570169; nothing is asked of the content
    ///     provider. Controls that must fail: a document built without the
    ///     members states neither (Shared then opens at its 60 degrees and fills the view); the shape with width and
    ///     height swapped, 156 / 176 = 0.8863636, lies more than 0.2 away.
    /// </summary>
    [Fact]
    public void Builder_StatesTheLensAndTheMatchedStart()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        var map = layout.Map(2);
        Assert.NotNull(map);
        var content = new RecordingContent();

        var document = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, Grid(35, ReturnPassage), layout,
            TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 2), content).Document;

        Assert.Equal<float?>(TravelsSceneCamera.VerticalFieldOfViewRadians, document.VerticalFieldOfViewRadians);
        Assert.Equal(0.567826, document.VerticalFieldOfViewRadians ?? 0f, 1e-5);
        Assert.Equal<double?>(TravelsSceneCamera.PreferredAspectRatio, document.PreferredAspectRatio);
        Assert.Equal(1.1282051282051282, document.PreferredAspectRatio ?? 0d, 1e-15);
        Assert.True(Math.Abs((document.PreferredAspectRatio ?? 0d) - 156d / 176) > 0.2, "width and height swapped");
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(2520f, pose.Position.X);
        Assert.Equal(111.972, pose.Position.Y, 1e-3);
        Assert.Equal(-25f, pose.Position.Z);
        var forward = pose.Forward;
        var flat = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        Assert.Equal(-0.0074817, forward.X / flat, 1e-6);
        Assert.Equal(-0.9999720, forward.Z / flat, 1e-6);
        Assert.Equal(StormholdSlope, -forward.Y / flat, 1e-6);
        Assert.Empty(content.Keys);

        var plain = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, document.Bounds);
        Assert.Null(plain.VerticalFieldOfViewRadians);
        Assert.Null(plain.PreferredAspectRatio);
    }

    /// <summary>A square grid of rock with the given cells open, in the engine's order (byte size x + y).</summary>
    private static TravelsInteriorGrid Grid(int size, (int X, int Y)[] open)
    {
        var cells = new byte[size * size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var (x, y) in open)
        {
            cells[TravelsInteriorGrid.Offset(size, x, y)] = (byte)TravelsCellBits.Open;
        }

        return new TravelsInteriorGrid(size, cells);
    }

    /// <summary>A content provider that records every key it is asked for and resolves none.</summary>
    private sealed class RecordingContent : IWorldSceneContentProvider
    {
        /// <summary>The keys asked for, in order.</summary>
        public List<string> Keys { get; } = [];

        /// <inheritdoc />
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
        {
            Keys.Add(modelKey);
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        /// <inheritdoc />
        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken)
        {
            Keys.Add(spriteKey);
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
