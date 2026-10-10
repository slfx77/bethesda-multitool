using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Arena's walk motion (<see cref="ArenaWalkMotion" />), the stated choices the Shared camera carries for ACD.EXE's
///     pace (B7b, 2026-10-10), driven through the Shared camera's own walk integrator over the Arena collision: the
///     step up is instant as the game's (the Shared default eases it), and a jump peaks 30 above the standing eye (the
///     Shared default rises far higher).
/// </summary>
public sealed class ArenaWalkMotionTests
{
    private static readonly Vector3 Forward = Vector3.UnitZ;

    /// <summary>
    ///     The options: eye 60 (ACD.EXE's C3D2), 364 units per second (20 a frame at the 18.2 Hz timer cap), gravity 1,300,
    ///     the launch speed whose apex is 30, no ceiling headroom, an instant step and a one-unit fall threshold; every Arena
    ///     scene document carries them.
    /// </summary>
    [Fact]
    public void Options_CarryTheStatedChoices_AndEveryArenaSceneCarriesThem()
    {
        var options = ArenaWalkMotion.Options;

        Assert.Equal(Vector3.UnitY, options.WorldUp);
        Assert.Equal(60f, options.EyeHeight);
        Assert.Equal(364f, options.WalkSpeed);
        Assert.Equal(20 * ArenaWalkMotion.TimerTicksPerSecond, options.WalkSpeed, 0.5);
        Assert.Equal(1300f, options.Gravity);
        Assert.Equal(30.0, (double)options.JumpSpeed * options.JumpSpeed / (2.0 * options.Gravity), 1e-3);
        Assert.Equal(0f, options.CeilingHeadroom);
        Assert.Equal(1_000_000f, options.StepSmoothingRate);
        Assert.Equal(1f, options.FallThreshold);

        var planes = ArenaWorldTestData.Planes(2, 2);
        var scene = ArenaWorldSceneBuilder.Build(ArenaWorldTestData.Level(planes), new NoContent());
        Assert.Same(options, scene.MotionOptions);
    }

    /// <summary>
    ///     A walker heading west from a floor voxel into a 0..44 platform under a <c>*CEILING</c> of 150 (stepped onto: 104
    ///     is under the ceiling and 44 is a step of no more than 48) stands 104 high in the very sample its eye crosses into
    ///     the platform's voxel, as ACD.EXE writes the new eye in the same frame (0000:FADA); the Shared default's easing
    ///     would leave it near 91 after the same 0.1 s.
    /// </summary>
    [Fact]
    public void StepUp_IsInstant()
    {
        var token = TestContext.Current.CancellationToken;
        var collision = Level(platform: 0x3001);

        var eyes = Walk(ArenaWalkMotion.Options, collision, token);
        var eased = Walk(new CameraMotionOptions(Vector3.UnitY, eyeHeight: 60, walkSpeed: 364), collision, token);

        Assert.Equal(60f, eyes[0]);
        Assert.Equal(104f, eyes[1]);
        Assert.InRange(eased[1], 90f, 92f);
    }

    /// <summary>
    ///     A jump from the floor peaks 30 above the standing eye (the game's ten-frame table, 2826:01DB), within what the
    ///     Shared camera's step integration loses at a 1 ms step; the Shared default (700 at 1,500, 8 below the 150
    ///     ceiling) would rise 82.
    /// </summary>
    [Fact]
    public void Jump_PeaksThirtyAboveTheEye()
    {
        var token = TestContext.Current.CancellationToken;
        var collision = Level(platform: 0);

        var apex = JumpApex(ArenaWalkMotion.Options, collision, token);
        var shared = JumpApex(new CameraMotionOptions(Vector3.UnitY, eyeHeight: 60, walkSpeed: 364), collision, token);

        Assert.InRange(apex, 29.5f, 30f);
        Assert.True(shared > 31f, "the Shared default jump rises " + shared);
    }

    /// <summary>The eye's height after seating and after each of two 0.1 s walking samples heading west.</summary>
    private static float[] Walk(CameraMotionOptions options, ArenaVoxelCollision collision, CancellationToken token)
    {
        var camera = Camera(new Vector3(320, 60, 64));
        var result = CameraMotion.Advance(camera, CameraMotion.Create(options, CameraMotionMode.Walk, collision), default,
            0, collision, token);
        var heights = new List<float>();
        for (var sample = 0; sample < 2; sample++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(Forward, default), 0.1f,
                collision, token);
            heights.Add(result.Camera.Pose.Position.Y);
        }

        return [.. heights];
    }

    /// <summary>How far above the standing eye a held jump rises, integrated at 1 ms.</summary>
    private static float JumpApex(CameraMotionOptions options, ArenaVoxelCollision collision, CancellationToken token)
    {
        var camera = Camera(new Vector3(320, 60, 64));
        var result = CameraMotion.Advance(camera, CameraMotion.Create(options, CameraMotionMode.Walk, collision), default,
            0, collision, token);
        var standing = result.Camera.Pose.Position.Y;
        var apex = standing;
        for (var sample = 0; sample < 2000; sample++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(default, default, jump: true),
                0.001f, collision, token);
            apex = Math.Max(apex, result.Camera.Pose.Position.Y);
            if (result.Motion.IsAirborne && result.Motion.VerticalVelocity <= 0)
            {
                break;
            }
        }

        return apex - standing;
    }

    /// <summary>
    ///     A 3 x 1 interior under a <c>*CEILING</c> of 150: the walker's floor voxel at column 0 (document X 320), the
    ///     platform word (or open floor) at column 1 (X 192), open floor at column 2.
    /// </summary>
    private static ArenaVoxelCollision Level(ushort platform)
    {
        var planes = ArenaWorldTestData.Planes(3, 1);
        ArenaWorldTestData.Set(planes.Map1, 3, 1, 0, platform);
        var textures = ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText("@FLOORS\r\n*CEILING 150\r\nfloor.img\r\n",
            "T.INF"));
        return new ArenaVoxelCollision(planes, ArenaMapKind.Interior, textures);
    }

    /// <summary>A camera at an eye facing west (document -X), the direction the walk heads.</summary>
    private static CameraNavigationState Camera(Vector3 eye)
    {
        return new CameraNavigationState(eye, eye - new Vector3(100, 0, 0), Vector3.UnitY,
            CameraLens.Perspective(1, 1, 100_000), new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));
    }

    /// <summary>A content provider that resolves nothing.</summary>
    private sealed class NoContent : IWorldSceneContentProvider
    {
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
