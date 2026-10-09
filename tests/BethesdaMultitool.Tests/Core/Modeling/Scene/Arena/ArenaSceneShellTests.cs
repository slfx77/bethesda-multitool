using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The S5 hunks of the <c>scene</c> shell on a synthetic Arena data folder (GLOBAL.BSA, TEMPLATE.DAT, PAL.COL, a loose
///     map): the classic companions resolve an Arena name loose first and then inside GLOBAL.BSA, <c>scene info</c> reads a
///     loose map and a GLOBAL.BSA entry, and <c>scene convert</c> writes a GLB whose wall stands where A.EXE draws it. Only
///     the GLB writer runs.
/// </summary>
public sealed class ArenaSceneShellTests : IDisposable
{
    /// <summary>An archived .DFA's bytes; the resolver serves them verbatim, so their content need not decode.</summary>
    private static readonly byte[] FountainBytes = [1, 0, 0, 0, 0, 0, 4, 0, 4, 0, 0, 0];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-arena-shell-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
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
    ///     TEST.INF exists only inside GLOBAL.BSA and resolves there (any case); FLOOR.IMG exists in both and the loose copy
    ///     wins, the game's own precedence; PAL.COL keeps the .COL rule (loose). FOUNT.DFA, an animated flat's sprite (slice
    ///     B11), exists only inside GLOBAL.BSA and resolves there too: every retail .DFA is archived, and before the rule took
    ///     .DFA names (2026-10-09) none resolved, so no retail .DFA flat drew.
    /// </summary>
    [Fact]
    public async Task Companions_ResolveAnArenaNameLooseFirstThenInGlobalBsa()
    {
        var map = Install();
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        await using var owner = new InMemoryAssetSource();
        var item = new ModelSourceItem(owner, owner.Add("TEST.MIF", [0]));
        var cancellationToken = TestContext.Current.CancellationToken;

        var inf = Assert.Single(await companions.ResolveAsync(item, "test.inf", cancellationToken));
        var floor = Assert.Single(await companions.ResolveAsync(item, "FLOOR.IMG", cancellationToken));
        var palette = Assert.Single(await companions.ResolveAsync(item, "PAL.COL", cancellationToken));
        var fountain = Assert.Single(await companions.ResolveAsync(item, "fount.dfa", cancellationToken));

        Assert.Equal("0/global-bsa/TEST.INF", inf.Reference.Path);
        Assert.Equal(ArenaSceneTestData.EncipheredInf(), await ReadAsync(inf));
        Assert.Equal("0/root/FLOOR.IMG", floor.Reference.Path);
        Assert.Equal(ArenaSceneTestData.Wall(200), await ReadAsync(floor));
        Assert.Equal("0/root/PAL.COL", palette.Reference.Path);
        Assert.Equal("0/global-bsa/FOUNT.DFA", fountain.Reference.Path);
        Assert.Equal(FountainBytes, await ReadAsync(fountain));
        Assert.True(File.Exists(map));
    }

    /// <summary>
    ///     <c>scene info</c> reads the loose map and the map inside GLOBAL.BSA through the Arena reader, both declaring the
    ///     3D-with-2D dimension.
    /// </summary>
    [Fact]
    public async Task Info_ReadsALooseMapAndAGlobalBsaEntry()
    {
        var map = Install();
        var cancellationToken = TestContext.Current.CancellationToken;

        var loose = await BethesdaSceneWorkflow.InfoAsync(map, null, null, null, AmpleMemory(), cancellationToken);
        var entry = await BethesdaSceneWorkflow.InfoAsync(Path.Combine(_directory, "GLOBAL.BSA"), "ARCHIVE.MIF", null,
            null, AmpleMemory(), cancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, loose.Status);
        Assert.Equal(ArenaSceneFormat.MifFormatId, loose.Document!.Format);
        Assert.Equal(SceneDimension.ThreeDWithTwoD, BethesdaSceneWorkflow.DescribeDimension(loose));
        Assert.Equal(ModelInfoStatus.Completed, entry.Status);
        Assert.Equal(ArenaSceneFormat.MifFormatId, entry.Document!.Format);
    }

    /// <summary>
    ///     <c>scene convert</c> writes one GLB: both slot images embedded, and the wall at column 0, row 0 of the 4 x 3 map
    ///     at X 6 to 8 m and Z 0 to 2 m (native 384 to 512 and 0 to 128 at 1/64 m), the north-east corner, through the
    ///     writer's unit parent and without any rotation (the basis is +Y up).
    /// </summary>
    [Fact]
    public async Task Convert_WritesAGlbWhoseWallStandsAtTheNorthEastCorner()
    {
        var map = Install();
        var output = Path.Combine(_directory, "out");
        var cancellationToken = TestContext.Current.CancellationToken;

        var result = await BethesdaSceneWorkflow.ConvertAsync(map, null, false, output, new ModelConvertOptions("glb"),
            null, memory: AmpleMemory(), cancellationToken: cancellationToken);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, cancellationToken));
        Assert.Equal(2, model.LogicalImages.Count);
        var node = Assert.Single(model.LogicalNodes, static n => n.Mesh is not null);
        var wall = node.Mesh!.Primitives.Where(static p => p.Material?.Name == "WALL.IMG")
            .SelectMany(static p => p.GetVertexAccessor("POSITION").AsVector3Array())
            .Select(position => Vector3.Transform(position, node.WorldMatrix)).ToList();
        Assert.NotEmpty(wall);
        Assert.Equal(6f, wall.Min(static p => p.X), 4);
        Assert.Equal(8f, wall.Max(static p => p.X), 4);
        Assert.Equal(0f, wall.Min(static p => p.Z), 4);
        Assert.Equal(2f, wall.Max(static p => p.Z), 4);
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    private static async Task<byte[]> ReadAsync(ModelSourceItem item)
    {
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
        return copy.ToArray();
    }

    /// <summary>
    ///     Writes an Arena data folder: GLOBAL.BSA (the enciphered TEST.INF, FLOOR.IMG, WALL.IMG, UP.IMG, ARCHIVE.MIF and FOUNT.DFA),
    ///     TEMPLATE.DAT (with GLOBAL.BSA, the install markers), PAL.COL, a loose FLOOR.IMG that differs from the archived
    ///     one, and the loose TEST.MIF: a 4 x 3 map with one wall at column 0, row 0.
    /// </summary>
    private string Install()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202);
        var bytes = map.Build();
        File.WriteAllBytes(Path.Combine(_directory, "GLOBAL.BSA"), ArenaSceneTestData.GlobalBsa(
            ("TEST.INF", ArenaSceneTestData.EncipheredInf()), ("FLOOR.IMG", ArenaSceneTestData.Wall(1)),
            ("WALL.IMG", ArenaSceneTestData.Wall(70)), ("UP.IMG", ArenaSceneTestData.Wall(140)),
            ("ARCHIVE.MIF", bytes), ("FOUNT.DFA", FountainBytes)));
        File.WriteAllBytes(Path.Combine(_directory, "TEMPLATE.DAT"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(_directory, "PAL.COL"), ArenaSceneTestData.PalCol());
        File.WriteAllBytes(Path.Combine(_directory, "FLOOR.IMG"), ArenaSceneTestData.Wall(200));
        var path = Path.Combine(_directory, "TEST.MIF");
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
