using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Faithful walk of one install (<see cref="TravelsFaithfulWalk" />) over the synthetic Stormhold install with
///     the scene pictures (<see cref="TravelsSceneTestInstalls.StormholdJar" />: the two-arm graph, the wall 139 high,
///     the eye at 111.972), in the camp's scene (map 1): the camp at layout (8, 8), map 2 beyond its north edge at
///     (0, -27).
/// </summary>
/// <remarks>
///     <para>
///         <b>Cells</b> the walks below pass through: the camp's middle column 9 (open from edge to edge: the hub's
///         layout rule 5, <c>TravelsDungeonLayout</c>; Measured open from (9, 10) to (9, 0) in the running Stormhold,
///         TestOutput/mobile-20261111/TRAVELS-3D/emulator/COMPARE-VIEW.md line 18) and map 2's return passage, column 17
///         rows 30 to 34 (code 3, south, 5 deep: rule 4). The install holds no object table, so no monster stands
///         anywhere.
///     </para>
///     <para>
///         <b>Poses</b> as in <c>TravelsScreenWorldWalkTests.ScenePose_IsLocatedBackToItsPlace</c>: the camp's (9, 10)
///         north from Z 2711; map 2's (17, 34) north from Z 1127; the camp's (9, 0) south from Z 1152 + 72 - 47 = 1177.
///     </para>
/// </remarks>
public sealed class TravelsFaithfulWalkTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     An eye at (2520, 112, 2711) looking north and a little down stands in the camp's (9, 10) (u 17, v 18): the walk
    ///     begins there facing north, with a picture of 109,824 bytes and the pose (2520, 2711). Control: a facing taken
    ///     from the pitch gives no north.
    /// </summary>
    [Fact]
    public void Begin_TakesTheEyesCellAndFacing()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);

        var update = walk.Begin(1, new Vector3(2520, 112, 2711), new Vector3(0, -0.1f, -1), true, Token);

        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), update.State);
        Assert.NotNull(update.Rgba);
        Assert.Equal(109824, update.Rgba.Length);
        Assert.Null(update.Refusal);
        Assert.False(update.StartedAtSceneStart);
        Assert.True(update.ObjectsShown);
        Assert.NotNull(update.Pose);
        Assert.Equal(2520f, update.Pose.Position.X);
        Assert.Equal(2711f, update.Pose.Position.Z);
    }

    /// <summary>
    ///     A walk of a source drawn under the game's depth scale hands back poses by the scale's rule: the same eye
    ///     (2520, 2711), looking exactly north, level and unturned, so the 3D camera it puts back shows no side art on
    ///     the walls ahead; the cached picture's path (the return to 3D) and one move on keep the rule. Control: the walk
    ///     without the scale looks down and is turned.
    /// </summary>
    [Fact]
    public void Begin_UnderTheGameLens_PosesLevelAndUnturned()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var lens = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0, true);
        var real = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);

        var update = lens.Begin(1, new Vector3(2520, 112, 2711), new Vector3(0, -0.1f, -1), true, Token);
        var control = real.Begin(1, new Vector3(2520, 112, 2711), new Vector3(0, -0.1f, -1), true, Token);

        Assert.True(lens.GameLens);
        Assert.False(real.GameLens);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), update.State);
        Assert.NotNull(update.Pose);
        Assert.Equal(new Vector3(2520f, update.Pose.Position.Y, 2711f), update.Pose.Position);
        Assert.Equal(-Vector3.UnitZ, update.Pose.Forward);
        Assert.NotNull(control.Pose);
        Assert.Equal(update.Pose.Position, control.Pose.Position);
        Assert.True(control.Pose.Forward.Y < 0f, "the real lens's pose looks down");
        Assert.NotEqual(0f, control.Pose.Forward.X);

        // The return to 3D takes the cached picture's path (Rescene), which builds its own pose.
        var again = lens.Rescene(1, Token);
        Assert.Same(update.Rgba, again.Rgba);
        Assert.NotNull(again.Pose);
        Assert.Equal(-Vector3.UnitZ, again.Pose.Forward);

        var turned = lens.Step(TravelsWalkAction.TurnRight, 1, Token);
        Assert.NotNull(turned.Pose);
        Assert.Equal(Vector3.UnitX, turned.Pose.Forward);
    }

    /// <summary>
    ///     An eye in the camp's (0, 0), rock (1224, 100, 1224: u = v = 8), and an eye in no map's cell (-5000, 100,
    ///     -5000) begin where the scene starts, (9, 10) north, and say so; without an eye the walk begins there too and
    ///     says nothing. Control: a carry that kept the rock cell gives (1, 0, 0, 1).
    /// </summary>
    [Fact]
    public void Begin_OutOfAStandingCell_StartsWhereTheSceneStarts()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);

        var rock = walk.Begin(1, new Vector3(1224, 100, 1224), -Vector3.UnitZ, true, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), rock.State);
        Assert.True(rock.StartedAtSceneStart);

        var nowhere = walk.Begin(1, new Vector3(-5000, 100, -5000), -Vector3.UnitZ, true, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), nowhere.State);
        Assert.True(nowhere.StartedAtSceneStart);

        var none = walk.Begin(1, null, -Vector3.UnitZ, true, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), none.State);
        Assert.False(none.StartedAtSceneStart);
    }

    /// <summary>
    ///     From the scene's start (9, 10) north: ten steps forward reach (9, 0), each accepted; the eleventh crosses the
    ///     camp's north edge into map 2 at (9 + 8, 34) = (17, 34), pose Z 1127; four more reach (17, 30); two right turns
    ///     face south; four steps come back to (17, 34); the next crosses map 2's south edge into the camp at
    ///     (17 - 8, 0) = (9, 0) facing south, pose Z 1177. Control: the hub shift left out ends the eleventh step in map
    ///     2's (9, 34), rock, refused.
    /// </summary>
    [Fact]
    public void Walk_FromTheCampIntoMapTwoAndBack()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), walk.Begin(1, null, -Vector3.UnitZ, true, Token).State);

        Repeat(walk, TravelsWalkAction.Forward, 10);
        var crossing = walk.Step(TravelsWalkAction.Forward, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(2, 17, 34, 1), crossing.State);
        Assert.NotNull(crossing.Pose);
        Assert.Equal(1127f, crossing.Pose.Position.Z);

        Repeat(walk, TravelsWalkAction.Forward, 4);
        Repeat(walk, TravelsWalkAction.TurnRight, 2);
        var back = Repeat(walk, TravelsWalkAction.Forward, 4);
        Assert.Equal<TravelsWalkState?>(S(2, 17, 34, 3), back.State);

        var home = walk.Step(TravelsWalkAction.Forward, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 0, 3), home.State);
        Assert.NotNull(home.Pose);
        Assert.Equal(1177f, home.Pose.Position.Z);
    }

    /// <summary>
    ///     After the crossing into map 2's (17, 34) north (pose Z 1127 in the camp's scene), <c>Rescene(2)</c> keeps
    ///     the state and the same picture array (no compose) and gives the pose in map 2's own scene, where map 2
    ///     stands at layout (0, -35): middle Z 144 (-35 + 34) + 72 = -72, the eye 47 back toward the south, Z -25.
    ///     Controls: a Rescene that composes again returns another array; one that kept the camp's scene gives Z 1127.
    /// </summary>
    [Fact]
    public void Rescene_KeepsThePictureAndTakesTheNewScenesPose()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 10, 1), walk.Begin(1, null, -Vector3.UnitZ, true, Token).State);
        Repeat(walk, TravelsWalkAction.Forward, 10);
        var crossing = walk.Step(TravelsWalkAction.Forward, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(2, 17, 34, 1), crossing.State);
        Assert.NotNull(crossing.Rgba);

        var rescened = walk.Rescene(2, Token);

        Assert.Equal<TravelsWalkState?>(S(2, 17, 34, 1), rescened.State);
        Assert.Same(crossing.Rgba, rescened.Rgba);
        Assert.Null(rescened.Step);
        Assert.NotNull(rescened.Pose);
        Assert.Equal(2520f, rescened.Pose.Position.X);
        Assert.Equal(-25f, rescened.Pose.Position.Z);
    }

    /// <summary>
    ///     Begun with the objects hidden in the camp's (12, 14) facing north (an eye at (2952, 112, 3240): u 20,
    ///     v 22), the walk says so; <c>ShowObjects(true)</c> keeps the state and says the objects are shown, and the
    ///     step north onto (12, 13), a person of the camp's pattern (bit 32), is then refused as a person; with the
    ///     objects hidden again the same step enters (12, 13). The fixture holds the two view pictures and no object
    ///     picture, so the picture with the person in view is refused in the export's words while the state and the
    ///     blocking stand, and the picture is back once the objects are hidden. Controls: a ShowObjects that redrew
    ///     but kept the old objects state for the walk enters (12, 13) on the first step; one that kept the new state
    ///     on hiding refuses the second; one that drew no objects when shown returns a picture where the refusal is
    ///     expected.
    /// </summary>
    [Fact]
    public void ShowObjects_ChangesWhatBlocksTheWalk()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);
        var hidden = walk.Begin(1, new Vector3(2952, 112, 3240), -Vector3.UnitZ, false, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 12, 14, 1), hidden.State);
        Assert.False(hidden.ObjectsShown);
        Assert.NotNull(hidden.Rgba);

        var shown = walk.ShowObjects(true, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 12, 14, 1), shown.State);
        Assert.True(shown.ObjectsShown);
        Assert.Null(shown.Rgba);
        Assert.NotNull(shown.Refusal);
        Assert.Contains("draws its objects from", shown.Refusal, StringComparison.Ordinal);
        var refused = walk.Step(TravelsWalkAction.Forward, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 12, 14, 1), refused.State);
        Assert.NotNull(refused.Step);
        Assert.Equal(TravelsWalkRefusal.Person, refused.Step.Refusal);

        var hiddenAgain = walk.ShowObjects(false, 1, Token);
        Assert.False(hiddenAgain.ObjectsShown);
        Assert.NotNull(hiddenAgain.Rgba);
        var entered = walk.Step(TravelsWalkAction.Forward, 1, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 12, 13, 1), entered.State);
        Assert.NotNull(entered.Step);
        Assert.Equal(TravelsWalkRefusal.None, entered.Step.Refusal);
    }

    /// <summary>
    ///     The camp's (9, 18) facing south (an eye at (2520, 100, 3816), v 26, facing +Z): the camp's row names no map
    ///     beyond its south edge, so a forward step is refused, the state kept, the same picture kept (no compose) and
    ///     the pose still given. A weak control, labeled so: a walk that composed again returns another array.
    /// </summary>
    [Fact]
    public void Step_AtAnEdgeWithoutNeighbor_KeepsThePicture()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);
        var first = walk.Begin(1, new Vector3(2520, 100, 3816), Vector3.UnitZ, true, Token);
        Assert.Equal<TravelsWalkState?>(S(1, 9, 18, 3), first.State);
        Assert.NotNull(first.Rgba);

        var refused = walk.Step(TravelsWalkAction.Forward, 1, Token);

        Assert.Equal<TravelsWalkState?>(S(1, 9, 18, 3), refused.State);
        Assert.NotNull(refused.Step);
        Assert.Equal(TravelsWalkRefusal.NoMapBeyond, refused.Step.Refusal);
        Assert.Same(first.Rgba, refused.Rgba);
        Assert.NotNull(refused.Pose);
    }

    /// <summary>
    ///     A Stormhold JAR without <c>geomin.dat</c>: no state, no picture, the follower's text
    ///     (<c>TravelsScreenFollowerTests.Next_ReportsAnInstallThatDoesNotReadOnce</c>), the same text again for a later
    ///     update; a move before a state is refused. Control: none beyond the text.
    /// </summary>
    [Fact]
    public void Install_WithoutGeomin_IsRefused()
    {
        const string Refusal =
            "The Stormhold install offers no maps: the install holds no geomin.dat, the map graph the layout is " +
            "placed from.";
        using var install = TravelsWorldTestData.WriteJar(TravelsWorldTestData.StormholdFiles(null));
        var walk = new TravelsFaithfulWalk(BethesdaGame.Stormhold, install.Root, 0);

        var update = walk.Begin(1, null, -Vector3.UnitZ, true, Token);

        Assert.Null(update.State);
        Assert.Null(update.Rgba);
        Assert.Equal(Refusal, update.Refusal);
        Assert.Equal(Refusal, walk.ShowObjects(false, 1, Token).Refusal);
        Assert.Throws<InvalidOperationException>(() => walk.Step(TravelsWalkAction.Forward, 1, Token));
    }

    /// <summary>
    ///     The camera that stands at a pose keeps the current camera's lens and limits (the same instances) and its
    ///     eye-to-pivot distance (within 1e-3), and looks along the pose: eye (10, 20, 30), forward (1, 0, 0) within
    ///     1e-5. Controls: a camera built with a fixed distance; one that drops the current lens or limits.
    /// </summary>
    [Fact]
    public void Camera_LooksAlongThePoseWithTheCurrentLens()
    {
        var document = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, new Bounds3(new Vector3(-100), new Vector3(100)))
        {
            StartPose = new CameraPose(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY)
        };
        var current = WorldSceneCameraPlan.CreateStartCamera(document, Vector3.UnitY,
            WorldSceneCameraPlan.CreateMotionOptions(document, Vector3.UnitY), 16f / 9);
        var pose = new CameraPose(new Vector3(10, 20, 30), Vector3.UnitX, Vector3.UnitY);

        var camera = TravelsFaithfulWalk.Camera(pose, current);

        Assert.Equal(new Vector3(10, 20, 30), camera.Pose.Position);
        Assert.Equal(1.0, camera.Pose.Forward.X, 1e-5);
        Assert.Equal(0.0, camera.Pose.Forward.Y, 1e-5);
        Assert.Equal(0.0, camera.Pose.Forward.Z, 1e-5);
        Assert.Same(current.Lens, camera.Lens);
        Assert.Same(current.Limits, camera.Limits);
        Assert.Equal(current.Distance, camera.Distance, 1e-3);
    }

    /// <summary>A Stormhold state.</summary>
    private static TravelsWalkState S(int mapId, int x, int y, int facing)
    {
        return new TravelsWalkState(BethesdaGame.Stormhold, mapId, x, y, facing);
    }

    /// <summary>Repeats one move in the camp's scene, each accepted; the last update.</summary>
    private static TravelsFaithfulUpdate Repeat(TravelsFaithfulWalk walk, TravelsWalkAction action, int count)
    {
        TravelsFaithfulUpdate? last = null;
        for (var index = 0; index < count; index++)
        {
            last = walk.Step(action, 1, Token);
            Assert.NotNull(last.Step);
            Assert.True(last.Step.Refusal == TravelsWalkRefusal.None,
                $"{action} {index + 1} of {count} was refused: {last.Step.Refusal}");
        }

        Assert.NotNull(last);
        return last;
    }
}
