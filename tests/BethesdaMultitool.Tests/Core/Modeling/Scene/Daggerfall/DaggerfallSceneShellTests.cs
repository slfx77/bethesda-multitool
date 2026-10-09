using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using SharpGLTF.Schema2;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The S3 hunks of the <c>scene</c> shell on a synthetic ARENA2 folder: MAPS.BSA opens as a container of dungeons (a
///     real region table is no entry of it), a BLOCKS.BSA entry reads as an RDB block, the dungeon's memory estimate reads
///     its blocks through the operation's companions, the shell's companion bound admits the largest retail TEXTURE file,
///     and a converted GLB keeps every model placement proper (no reflection anywhere) and its billboards unreflected. Only
///     the GLB writer runs.
/// </summary>
public sealed class DaggerfallSceneShellTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-daggerfall-shell-").FullName;
    private readonly ClassicContainerFixture _fixture = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     <c>scene info MAPS.BSA -e "Daggerfall/Test Hold"</c> reads the dungeon (two slots of one block, whose TEXTURE.199
    ///     flat is a marker row in each slot and no node, so the editor layer stays empty; until B12 the two joined it as
    ///     billboards) and declares 3D; MAPDITEM.017, an entry of the archive itself, is not a dungeon.
    /// </summary>
    [Fact]
    public async Task Info_OpensMapsBsaAsDungeons()
    {
        var (maps, _) = Install();
        var result = await BethesdaSceneWorkflow.InfoAsync(maps, "Daggerfall/Test Hold", null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(DaggerfallDungeonSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal(SceneDimension.ThreeD, BethesdaSceneWorkflow.DescribeDimension(result));
        var editor = Assert.Single(result.Document.Layers,
            static layer => layer.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        Assert.Empty(editor.Members);
        await Assert.ThrowsAsync<FileNotFoundException>(() => BethesdaSceneWorkflow.InfoAsync(maps, "MAPDITEM.017", null,
            null, AmpleMemory(), TestContext.Current.CancellationToken));
    }

    /// <summary><c>scene info BLOCKS.BSA -e N0000000.RDB</c> reads the block alone.</summary>
    [Fact]
    public async Task Info_ReadsAnRdbEntryOfBlocksBsa()
    {
        var (_, blocks) = Install();
        var result = await BethesdaSceneWorkflow.InfoAsync(blocks, "N0000000.RDB", null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);
        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, result.Document!.Format);
    }

    /// <summary>
    ///     <c>scene convert</c> writes one GLB whose model placement roots and flat roots all keep a positive world
    ///     determinant: under the proper reader (Q = diag(1, -1, -1)) every model placement is Q R Q, a rotation, so nothing
    ///     is reflected under the writer's unreflected unit parent (the staged per-placement mirror gave the model roots a
    ///     negative one).
    /// </summary>
    [Fact]
    public async Task Convert_KeepsEveryPlacementProper()
    {
        var (maps, _) = Install();
        var output = Path.Combine(_directory, "out");
        var result = await BethesdaSceneWorkflow.ConvertAsync(maps, "Daggerfall/Test Hold", false, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, TestContext.Current.CancellationToken));
        foreach (var slot in new[] { "block:0/", "block:1/" })
        {
            var proper = Assert.Single(model.LogicalNodes, node => node.Name == slot + "object:0");
            Assert.True(proper.WorldMatrix.GetDeterminant() > 0, slot + "object:0");
            var billboard = Assert.Single(model.LogicalNodes, node => node.Name == slot + "flat:1");
            Assert.True(billboard.WorldMatrix.GetDeterminant() > 0, slot + "flat:1");
        }
    }

    /// <summary>
    ///     The shell's companion source for a Daggerfall input reads the largest companion a Daggerfall scene needs whole:
    ///     a TEXTURE file of the retail maximum, 983,853 bytes (TEXTURE.186, receipt <c>census_retail.json</c>). The shell
    ///     bounds every companion with a constant the Battlespire scene owns (1 MiB), so this pins the Daggerfall need
    ///     against it: lowering that bound below the retail maximum fails here instead of leaving a dungeon's flats
    ///     unresolved.
    /// </summary>
    [Fact]
    public async Task Companions_ReadTheLargestRetailTextureFileWhole()
    {
        var (maps, _) = Install();
        const int largest = 983_853;
        await File.WriteAllBytesAsync(Path.Combine(Path.GetDirectoryName(maps)!, "TEXTURE.186"), new byte[largest],
            TestContext.Current.CancellationToken);
        await using var companions = BethesdaSceneWorkflow.OpenCompanions(maps, null,
            BethesdaMultitool.Core.Modeling.ClassicModelInstall.Detect(maps));
        await using var owner = new InMemoryAssetSource();
        var item = Assert.Single(await companions.ResolveAsync(
            new Slfx77.Multitool.Core.Models.Sources.ModelSourceItem(owner, owner.Add("MAPS.BSA", [0])), "TEXTURE.186",
            TestContext.Current.CancellationToken));
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(largest, stream.Length);
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>
    ///     Writes an ARENA2 folder: BLOCKS.BSA with N0000000.RDB (a quarter-turned model of id 5090, an ordinary flat and an
    ///     editor flat, TEXTURE.199 record 0, a plain marker), ARCH3D.BSA with id 5090, ART_PAL.COL, TEXTURE.210, TEXTURE.199,
    ///     and a MAPS.BSA whose Daggerfall region (017) holds "Test Hold", two slots of that block at (0, 0) and (0, -1).
    /// </summary>
    private (string Maps, string Blocks) Install()
    {
        var arena2 = Directory.CreateDirectory(Path.Combine(_directory, "ARENA2")).FullName;
        var block = new DaggerfallTestBlockBuilder();
        block.Reference(0, "05090");
        block.AddModel(0, (100, 0, 100), (0, 512, 0), 0);
        block.AddFlat(0, (50, 0, 50), 210, 0);
        block.AddFlat(0, (60, 0, 60), 199, 0);
        var blocks = Path.Combine(arena2, "BLOCKS.BSA");
        File.Copy(_fixture.WriteNamedBsa(("N0000000.RDB", block.Build(), false)), blocks, true);
        File.Copy(_fixture.WriteNumberedBsa((5090, DaggerfallSceneTestSupport.SolidMesh())),
            Path.Combine(arena2, "ARCH3D.BSA"), true);
        File.WriteAllBytes(Path.Combine(arena2, "ART_PAL.COL"), DaggerfallSceneTestSupport.Palette());
        File.WriteAllBytes(Path.Combine(arena2, "TEXTURE.210"), DaggerfallSceneTestSupport.Sprites(0, (2, 4)));
        File.WriteAllBytes(Path.Combine(arena2, "TEXTURE.199"), DaggerfallSceneTestSupport.Sprites(0, (4, 4)));
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 0, true), new Slot(0, -1, 0, 0)]);
        var maps = Path.Combine(arena2, "MAPS.BSA");
        File.Copy(_fixture.WriteNamedBsa(DaggerfallTestDungeonBuilder.MapsEntries(new Dictionary<int, byte[]>
        {
            [17] = DaggerfallTestDungeonBuilder.Table(record)
        })), maps, true);
        return (maps, blocks);
    }
}
