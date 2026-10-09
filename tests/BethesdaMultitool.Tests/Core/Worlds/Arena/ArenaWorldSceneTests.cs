using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena scene document (<see cref="ArenaWorldSceneBuilder" />): one identity instance of the level's geometry keyed
///     by the document identity, the scene readers' units, walk collision, and a start pose on the MHDR start point facing
///     north, or at the open voxel nearest the center.
/// </summary>
public sealed class ArenaWorldSceneTests
{
    /// <summary>
    ///     A 4 x 3 interior with a start point at native (192, 320): the eye stands 60 above the floor at document
    ///     (512 - 192, 60, 320) = (320, 60, 320) and looks north (-Z); the one instance is the geometry, keyed by the document
    ///     identity, placed with the identity transform; units are the readers' (64 per meter, Assumed).
    /// </summary>
    [Fact]
    public void Scene_StartsOnTheStartPointFacingNorth_WithOneGeometryInstance()
    {
        var planes = ArenaWorldTestData.Planes(4, 3);
        ArenaWorldTestData.Set(planes.Map1, 4, 0, 0, 0x0202);
        var level = ArenaWorldTestData.Level(planes,
            starts: [new ArenaMifStartPoint(ArenaWorldTestData.StartX, ArenaWorldTestData.StartZ)]);
        var content = new RecordingContent();

        var scene = ArenaWorldSceneBuilder.Build(level, content);

        Assert.NotNull(scene.StartPose);
        Assert.Equal(new Vector3(320, 60, 320), scene.StartPose.Position);
        Assert.True(Vector3.Distance(new Vector3(0, 0, -1), scene.StartPose.Forward) < 1e-6f);
        Assert.True(Vector3.Distance(Vector3.UnitY, scene.StartPose.Up) < 1e-6f);
        var geometry = Assert.Single(scene.Instances);
        Assert.Equal(ArenaWorldLegend.GeometryElement, geometry.Id);
        Assert.Equal(level.Document.Id, geometry.ModelKey);
        Assert.Equal(Matrix4x4.Identity, geometry.Transform);
        Assert.Same(content, scene.Content);
        Assert.True(scene.CanWalk);
        Assert.Same(ArenaSceneUnits.Units, scene.Units);
        Assert.Equal(64, scene.UnitsPerMeter, 9);
        Assert.Equal(new Vector3(0, 0, 0), scene.Bounds.Minimum);
        Assert.Equal(new Vector3(512, 100, 384), scene.Bounds.Maximum);
        Assert.Empty(scene.Billboards);
        Assert.Empty(content.Requested);
    }

    /// <summary>
    ///     MHDR stores no heading: the camera faces the compass heading with the longest open run from the start voxel, north
    ///     on a tie. A start at voxel (1, 1) of a 3 x 4 interior walled north, east and west of it faces south, (0, 0, 1),
    ///     down the two open voxels below it; facing north, the old default, would open on the wall (as Shornhelm's gate and
    ///     START.MIF's cell did, 240 units away).
    /// </summary>
    [Fact]
    public void Scene_StartFacesTheLongestOpenRun_NotTheWallBesideTheStart()
    {
        var planes = ArenaWorldTestData.Planes(3, 4);
        ArenaWorldTestData.Set(planes.Map1, 3, 1, 0, 0x0101);
        ArenaWorldTestData.Set(planes.Map1, 3, 0, 1, 0x0101);
        ArenaWorldTestData.Set(planes.Map1, 3, 2, 1, 0x0101);
        var level = ArenaWorldTestData.Level(planes, starts: [new ArenaMifStartPoint(192, 192)]);

        var scene = ArenaWorldSceneBuilder.Build(level, new RecordingContent());

        Assert.NotNull(scene.StartPose);
        Assert.Equal(new Vector3(192, 60, 192), scene.StartPose.Position);
        Assert.True(Vector3.Distance(new Vector3(0, 0, 1), scene.StartPose.Forward) < 1e-6f);
    }

    /// <summary>
    ///     Without a start point the camera opens at the open voxel nearest the center: on a 3 x 3 level walled everywhere
    ///     but (0, 0) and (2, 2), both two voxels from the center, the tie goes to the lower row, (0, 0), at document
    ///     (128 x 2.5, 60, 64).
    /// </summary>
    [Fact]
    public void Scene_WithoutAStartPoint_OpensAtTheOpenVoxelNearestTheCenter()
    {
        var planes = ArenaWorldTestData.Planes(3, 3);
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                if ((column, row) is not (0, 0) and not (2, 2))
                {
                    ArenaWorldTestData.Set(planes.Map1, 3, column, row, 0x0101);
                }
            }
        }

        var scene = ArenaWorldSceneBuilder.Build(ArenaWorldTestData.Level(planes), new RecordingContent());

        Assert.NotNull(scene.StartPose);
        Assert.Equal(new Vector3(320, 60, 64), scene.StartPose.Position);
    }

    /// <summary>A content provider that records the keys asked for and resolves nothing.</summary>
    private sealed class RecordingContent : IWorldSceneContentProvider
    {
        public List<string> Requested { get; } = [];

        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken = default)
        {
            Requested.Add(modelKey);
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken = default)
        {
            Requested.Add(spriteKey);
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
