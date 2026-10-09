using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the 2026-10-09 owner decisions on the retail install, START.MIF opened in
///     Explore &gt; Maps through the world source: its FLOR raster is the texture averages (no voxel left in a diagnostic
///     hue), and its scene declares the interior ceiling in the default-on <c>scene.ceilings</c> set.
/// </summary>
/// <remarks>
///     Every pinned figure was measured outside BMT on 2026-10-09 by a read-only Python pass over the install: START.MIF's
///     planes through the flats verifier's own LZHUF walker (TestOutput/arena-flats-re-20261009-verify/scripts/mifdata.py),
///     START.INF's slot list rebuilt by hand (FLOORA.SET #4 then FLOORB.SET #2, so FLOR ids 4 and 5 are FLOORB.SET's two
///     tiles), and the averages taken over FLOORB.SET's 4,096-byte tiles and rows 36 to 72 of WATERANI.RCI's frame 0 (bytes
///     11,520 to 23,359, the rows the 3D view binds) through the loose PAL.COL, each channel's mean rounded half up. The
///     whole frame averages (25, 44, 63) by the same pass, the near miss the pin discriminates. START.MIF is 50 x 50: FLOR ids 4 (1,913 voxels), 5 (323) and 0xD,
///     wet chasms (264); MAP1 1,631 solid walls, 41 raised platforms, 14 doors, 140 flats and 674 air; no MAP2; START.INF
///     declares no <c>*CEILING</c> and every texture it names resolves.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ArenaMapTextureColorsRetailTests
{
    private const int StartWidth = 50;
    private const int StartDepth = 50;

    /// <summary>START.MIF's voxels that are not solid walls: the cells its interior ceiling covers.</summary>
    private const int StartNonWallVoxels = 869;

    /// <summary>FLOORB.SET tile 0 through PAL.COL: FLOR id 4.</summary>
    private static readonly (byte R, byte G, byte B) FloorbTile0 = (62, 50, 43);

    /// <summary>FLOORB.SET tile 1 through PAL.COL: FLOR id 5.</summary>
    private static readonly (byte R, byte G, byte B) FloorbTile1 = (64, 52, 46);

    /// <summary>Rows 36 to 72 of WATERANI.RCI's frame 0 through PAL.COL: a wet chasm, FLOR id 0xD.</summary>
    private static readonly (byte R, byte G, byte B) WaterRows = (25, 45, 64);

    /// <summary>
    ///     Every FLOR pixel of START.MIF's map is its voxel's texture average (the voxel at column c, row r drawn at pixel
    ///     (49 - c, r)), never the diagnostic hue of its word: 1,913 + 323 + 264 voxels, all textured. MAP1 colors its walls,
    ///     platform tops and doors (1,686), leaves its air black (674) and keeps its 140 flats in their hues; nothing is
    ///     unresolved. The scene's model lists one ceiling node in the default-on <c>scene.ceilings</c> set, the level node's
    ///     last child, holding one quad under each of the 869 voxels that are not solid walls, all at the wall height 100.
    /// </summary>
    [Fact]
    public async Task StartMif_FlorRasterIsTextureAverages_AndItsSceneDeclaresItsCeiling()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif("START.MIF"), out var entry));
        Assert.True(source.TryGetTarget(entry.Id, out var target));
        var level = await source.LoadLevelAsync(target.Document!.Id, token);
        Assert.NotNull(level);
        Assert.Equal((StartWidth, StartDepth), (level.Planes.Width, level.Planes.Depth));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var floor = Assert.Single(map.Document.Layers.Single(static layer => layer.Id == ArenaWorldMapBuilder.FloorLayerId)
            .Rasters).Image;
        var counts = new Dictionary<(byte R, byte G, byte B), int>();
        for (var row = 0; row < StartDepth; row++)
        {
            for (var column = 0; column < StartWidth; column++)
            {
                var word = level.Planes.Floor[column + row * StartWidth];
                var expected = (word >> 8) switch
                {
                    4 => FloorbTile0,
                    5 => FloorbTile1,
                    0xD => WaterRows,
                    _ => throw new InvalidOperationException("START.MIF holds an unmeasured FLOR id " + (word >> 8) + ".")
                };
                var pixel = Pixel(floor, StartWidth - 1 - column, row);
                Assert.Equal(expected, pixel);
                Assert.NotEqual(VoxelLayerRasterizer.ColorFor(word), pixel);
                counts[pixel] = counts.GetValueOrDefault(pixel) + 1;
            }
        }

        Assert.Equal((1913, 323, 264), (counts[FloorbTile0], counts[FloorbTile1], counts[WaterRows]));
        var flor = map.Colors.CensusOf(ArenaMapPlane.Floor);
        Assert.Equal((2500, 0, 0, 0), (flor.Textured, flor.Empty, flor.Unresolved, flor.Untextured));
        var walls = map.Colors.CensusOf(ArenaMapPlane.Map1);
        Assert.Equal((1631 + 41 + 14, 674, 0, 140), (walls.Textured, walls.Empty, walls.Unresolved, walls.Untextured));

        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        var ceilings = Assert.Single(model.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings));
        Assert.True(ceilings.DefaultOn);
        var ceilingNode = Assert.Single(ceilings.Members);
        var root = model.Nodes[Assert.Single(Assert.Single(model.Scenes).RootNodeIndices)];
        Assert.Equal(ceilingNode, root.Children[^1]);
        var mesh = model.Meshes[model.Nodes[ceilingNode].MeshIndex!.Value];
        Assert.Equal(StartNonWallVoxels * 2, mesh.Primitives.Sum(static primitive => primitive.Indices.Count / 3));
        Assert.All(mesh.Primitives.SelectMany(static primitive => primitive.Vertices),
            static vertex => Assert.Equal(100f, vertex.Position.Y));
    }

    private static (byte R, byte G, byte B) Pixel(DecodedImage image, int x, int y)
    {
        var pixels = image.Pixels.Span;
        var offset = (y * image.Width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
    }

    private static ArenaWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaWorldSource.Open(root);
    }
}
