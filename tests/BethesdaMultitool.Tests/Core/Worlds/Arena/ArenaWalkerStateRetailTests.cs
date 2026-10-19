using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) of the walker state on the retail install: the stale eye target held per walker
///     (<see cref="ArenaWalkerState" />) over a real crossing. The walk-masks investigator's census lists 39300577.mif L00
///     (40, 52) and (43, 52), MAP1 0x8000, beside the platform 0x080B (top 17) as voxels where a walker coming off the platform
///     floats at its eye (<c>TestOutput/arena-walk-masks-re-20261013/out/wm_census.json</c>, examples I); the verifier
///     re-derived the mechanism by emulation (C4), not this example. Read for the walker-state package with the investigator's
///     data readers and the B7b verifier's emulated <c>*CEILING</c> state
///     (<c>TestOutput/arena-walker-state-20261014/receipts/retail_floating_check.py</c>): HALLS1.INF, D80C 135, the
///     platform words scaled to 0..17, flat 0 without F bit 0, and each platform north of its voxel, at (40, 51) and (43, 51).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWalkerStateRetailTests
{
    /// <summary>The map the census example comes from, a loose file in the Steam install.</summary>
    private const string MapName = "39300577.MIF";

    /// <summary>One frame at the 18.2 Hz cap.</summary>
    private const float Frame = (float)(1 / ArenaWalkMotion.TimerTicksPerSecond);

    /// <summary>How far a pinned eye may drift through single-precision samples.</summary>
    private const float Tolerance = 1e-3f;

    /// <summary>The eye on the platform: its top 17 + 60.</summary>
    private const float PlatformEye = 77f;

    /// <summary>
    ///     From the center of the platform 0x080B north of each 0x8000 (eye 77), walking south through the Shared camera for 8
    ///     frames at the cap: samples 4 to 8 lie in the flat's voxel, and in each the eye stays 77, not airborne, the walker's
    ///     target 17. The preconditions are asserted first: the words, the adjacency, D80C 135, the platform's top 17, the
    ///     flat no collider. Near miss (cycle 14's stateless members): a fresh walker's ground in the flat's voxel at that eye
    ///     is the base floor, 0, where the walk would fall.
    /// </summary>
    [Fact]
    public void StaleTarget_FloatsOffAHallPlatform()
    {
        using var library = OpenLibrary();
        var map = ArenaMifFile.Parse(library.ReadFile(MapName, out _)!, MapName);
        var level = map.Levels[0];
        var kind = ArenaLevelLibrary.KindOf(level);
        var inf = library.ResolveInf(ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null));
        Assert.Equal(ArenaMapKind.Interior, kind);
        Assert.NotNull(inf);
        Assert.Equal("HALLS1.INF", ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null), ignoreCase: true);
        var planes = ArenaLevelPlanes.FromMifLevel(level);
        var collision = new ArenaVoxelCollision(planes, kind, ArenaInfVoxelTextures.FromInf(inf), inf: inf,
            map2Chunk: level.Map2.Length > 0);
        Assert.Equal(135f, collision.WallHeight, Tolerance);

        int[] columns = [40, 43];
        foreach (var column in columns)
        {
            Assert.Equal((ushort)0x8000, ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, 52));
            Assert.Equal((ushort)0x080B, ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, 51));
            Assert.Equal(ArenaWalkShape.None, collision.ShapeAt(column, 52, PlatformEye));
            var platform = Center(planes.Width, column, 51, PlatformEye);
            var flat = Center(planes.Width, column, 52, PlatformEye);
            Assert.Equal(17f, collision.Ground(platform.X, platform.Z, PlatformEye));
            Assert.Equal(0f, collision.Ground(flat.X, flat.Z, PlatformEye));

            var crossing = WalkSouth(collision, platform, 8)
                .Where(static step => (int)MathF.Floor(step.Position.Z / 128) == 52).ToList();

            Assert.Equal(5, crossing.Count);
            Assert.All(crossing, static step =>
            {
                Assert.Equal(PlatformEye, step.Position.Y, Tolerance);
                Assert.False(step.Airborne);
                Assert.Equal(17f, Assert.IsType<ArenaWalkerState>(step.Walker).TargetGround);
            });
            Assert.All(crossing, step => Assert.Equal(column * 128f + 64, planes.Width * 128f - step.Position.X, Tolerance));
        }
    }

    /// <summary>
    ///     Seats a camera facing south (document +Z, heading 0) at a document position through the Shared camera and walks it
    ///     forward a number of frames at the cap; returns each frame's outcome.
    /// </summary>
    private static List<(Vector3 Position, bool Airborne, CameraWalkerState? Walker)> WalkSouth(
        ArenaVoxelCollision collision, Vector3 start, int frames)
    {
        var token = TestContext.Current.CancellationToken;
        var camera = new CameraNavigationState(start, start + new Vector3(0, 0, 100), Vector3.UnitY,
            CameraLens.Perspective(1, 1, 100_000), new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));
        var result = CameraMotion.Advance(camera,
            CameraMotion.Create(ArenaWalkMotion.Options, CameraMotionMode.Walk, collision), default, 0, collision, token);
        Assert.Equal(PlatformEye, result.Camera.Pose.Position.Y);
        var steps = new List<(Vector3 Position, bool Airborne, CameraWalkerState? Walker)>();
        for (var frame = 0; frame < frames; frame++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(Vector3.UnitZ, default), Frame,
                collision, token);
            steps.Add((result.Camera.Pose.Position, result.Motion.IsAirborne, result.Motion.Walker));
        }

        return steps;
    }

    /// <summary>The document position of a voxel's center at a height (document X = 128 W - native x).</summary>
    private static Vector3 Center(int width, int column, int row, float height)
    {
        return new Vector3(width * 128f - (column * 128f + 64), height, row * 128f + 64);
    }

    private static ArenaLevelLibrary OpenLibrary()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
    }
}
