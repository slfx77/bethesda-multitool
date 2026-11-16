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
///     The camera a Stormhold or Dawnstar scene opens with (<see cref="TravelsSceneCamera" />, TRAVELS-3D D7):
///     the lens, the tilt to the game's horizon row, the start eye inside the start cell's back edge, the
///     Inspection text and the builder's document.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b>, worked by hand (design 2.3): the lens 2 atan(78 / 288) = 2 x 0.2644884 =
///         0.528977 radians, 30.308 degrees; the slope (78 - horizon) / 288 of the synthetic arts of
///         <see cref="TravelsSceneTestPictures" />: Stormhold (horizon 9 + 139 x 7 / 36 = 36.028) 0.1457369,
///         Dawnstar's dungeon (42.75) 0.1223958, Dawnstar's town (47.116) 0.1072351. The eye stands
///         72 - 25 = 47 units back from the cell's middle along the facing, at the art's eye height (Stormhold
///         139 x 29 / 36 = 111.972).
///     </para>
/// </remarks>
public sealed class TravelsSceneCameraTests
{
    private const double StormholdSlope = 0.1457369;

    private const string StormholdCamera =
        "30.3 degrees from top to bottom; the eye 25 units inside the start cell's back edge, looking 8.3 degrees " +
        "down, so the horizon falls on row 36.028 of the game's 156 view rows (derived, bmt.travels.matched-camera/1)";

    // The only open cell of the start test's 5 x 5 grid.
    private static readonly (int X, int Y)[] OneCell = [(2, 3)];

    // Map 2's return passage (S2 4.2: five cells from the south edge's middle cell 17) and one side cell.
    private static readonly (int X, int Y)[] ReturnPassage =
        [(17, 30), (17, 31), (17, 32), (17, 33), (17, 34), (16, 30)];

    // The start eyes (X, Z) in cell (2, 3) for facings 1 to 4: the middle (360, 504) moved 47 units back.
    private static readonly Vector2[] Eyes = [new(360, 551), new(313, 504), new(360, 457), new(407, 504)];

    // The level directions (X, Z) of facings 1 to 4: north, east, south, west.
    private static readonly Vector2[] Levels = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    /// <summary>
    ///     The lens is the game's 156 view rows over the 288-pixel focal length: half the rows 78, the focal
    ///     length 288, 0.528977 radians (1e-6), 30.308 degrees (1e-3); the clearance is the walk body's 24 plus 1.
    ///     Control that must fail: Shared's default, pi / 3 = 1.0472, lies more than 0.5 away.
    /// </summary>
    [Fact]
    public void FieldOfView_IsTheViewsRowsOverTheFocalLength()
    {
        Assert.Equal(78, TravelsSceneCamera.ViewCenterRow);
        Assert.Equal(288, TravelsSceneLook.FocalPixels);
        Assert.Equal(25f, TravelsSceneCamera.BackEdgeClearance);
        Assert.Equal(0.528977, TravelsSceneCamera.VerticalFieldOfViewRadians, 1e-6);
        Assert.Equal(30.308, TravelsSceneCamera.VerticalFieldOfViewRadians * 180 / Math.PI, 1e-3);
        Assert.True(Math.PI / 3 - TravelsSceneCamera.VerticalFieldOfViewRadians > 0.5);
    }

    /// <summary>
    ///     The tilt's tangent is the art's slope: 0.1457369 for the synthetic Stormhold map 2, 0.1223958 for
    ///     Dawnstar's map 2 and 0.1072351 for its town (1e-6 each); the Inspection text of the Stormhold art is
    ///     exactly <see cref="StormholdCamera" />. Controls that must fail: a level camera (slope 0); the horizon
    ///     one row lower, (78 - 37.027778) / 288 = 0.1422646.
    /// </summary>
    [Fact]
    public void Tilt_BringsTheHorizonToTheGamesRow()
    {
        var stormhold = TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 2);
        var dungeon = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2);
        var town = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 1);

        var slope = Math.Tan(TravelsSceneCamera.Tilt(stormhold));
        Assert.Equal(StormholdSlope, slope, 1e-6);
        Assert.Equal(0.1223958, Math.Tan(TravelsSceneCamera.Tilt(dungeon)), 1e-6);
        Assert.Equal(0.1072351, Math.Tan(TravelsSceneCamera.Tilt(town)), 1e-6);
        Assert.Equal(StormholdCamera, TravelsSceneCamera.Describe(stormhold));
        Assert.True(slope > 0.1, "a level camera");
        Assert.True(Math.Abs(slope - 0.1422646) > 1e-3, "the horizon one row lower");
    }

    /// <summary>
    ///     A 5 x 5 grid open only at (2, 3), origin zero, the synthetic Stormhold art: for facings 1 to 4 the eye
    ///     stands at (360, 111.972, 551), (313, 111.972, 504), (360, 111.972, 457) and (407, 111.972, 504) (X and
    ///     Z exact, Y within 1e-3), each clear for the walk body; the forward's level part is the facing's
    ///     direction and its slope below level 0.1457369 (1e-6 each). Controls that must fail: the cell's middle
    ///     (360, 504) is no expected eye; a clearance of 24 facing north, (360, 552), puts the rear corners at
    ///     Z 576, row 4, rock, so the body is not clear; facing west, (408, 504), the same at X 432; a facing of 0
    ///     is refused.
    /// </summary>
    [Fact]
    public void StartPose_StandsInsideTheBackEdge_LookingDown()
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
        }

        Assert.False(collision.IsClear(360, 552));
        Assert.False(collision.IsClear(408, 504));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneCamera.StartPose(Vector3.Zero, new TravelsSceneStart(2, 3, 0, "test"), art));
    }

    /// <summary>
    ///     The builder's document of map 2 of the two-arm graph with the synthetic Stormhold art states the lens
    ///     (<see cref="TravelsSceneCamera.VerticalFieldOfViewRadians" />, 0.528977 within 1e-6) and the game's view
    ///     shape (<see cref="TravelsSceneCamera.PreferredAspectRatio" />, 176 / 156 = 44 / 39 = 1.1282051282051282
    ///     within 1e-15), and starts at the return doorway (17, 34) facing north, at (2520, 111.972, -25), sloping
    ///     0.1457369; nothing is asked of the content provider. Controls that must fail: a document built without the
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
        Assert.Equal(0.528977, document.VerticalFieldOfViewRadians ?? 0f, 1e-6);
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
        Assert.Equal(0.0, forward.X / flat, 1e-6);
        Assert.Equal(-1.0, forward.Z / flat, 1e-6);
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
