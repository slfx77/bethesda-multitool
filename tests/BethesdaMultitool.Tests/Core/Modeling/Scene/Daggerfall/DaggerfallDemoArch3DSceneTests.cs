using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     DF95-RDB-MODELS: the 1995 Daggerfall demos keep ARCH3D.BSA in Arena's container, whose records are NAMED five
///     decimal digits, three characters and <c>.3D</c> (<c>99800XXX.3D</c>), while an RDB block names its models by the
///     bare id (<c>99800</c>). <see cref="ClassicModelCompanions" /> answers a bare id at an ARCH3D.BSA location with
///     the FIRST Arena-form record, in FILE order, whose five-digit stem spells it (Assumed: the demo program's model
///     load is unread), and the record's container facts carry the id to the mesh reader. The fixtures put the
///     November shape first, <c>99800XXX.3D</c> before <c>99800ARW.3D</c>, so file order and name order disagree.
///     Near miss, today's behavior: the exact name lookup answers no bare id, so <c>scene info</c> on a loose 1995
///     block placed no model ("ARCH3D id 99800 is in no mesh source") and every assertion on a resolved mesh below
///     fails. The archive is written here in the demos' layout
///     (<see cref="DaggerfallSoundFileTests.ArenaFormArchive" />), the block with
///     <see cref="DaggerfallTestBlockBuilder" />, and no ART_PAL.COL ships, as in the demos.
/// </summary>
public sealed class DaggerfallDemoArch3DSceneTests : IDisposable
{
    private static readonly string[] PlacedIds = ["70506", "99800"];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-df95-arch3d-").FullName;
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
    ///     <c>scene info</c> on a loose 1995 block completes as an RDB scene (<see cref="ModelInfoResult" /> carries
    ///     only a summary), and the block read by the RDB scene reader through the companions that route opens
    ///     (<see cref="BethesdaSceneWorkflow.OpenCompanions" /> over the block's own folder, as <c>scene info</c> and
    ///     <c>scene convert</c> do) places its models:
    ///     the two placements of slot 99800 and the one of slot 70506 resolve, 99800 to <c>99800XXX.3D</c>, the first
    ///     in file order of the two records whose stem spells it (the later <c>99800ARW.3D</c> sorts first by name and
    ///     is a different mesh, so a name-order or last-wins pick would show), and 70506 to <c>70506012.3D</c> (a
    ///     reading of the leading run of digits would ask for 70,506,012). Each mesh's container row is the Arena form
    ///     with the id its name spells, and no placement stays unresolved.
    /// </summary>
    [Fact]
    public async Task SceneInfo_OnALoose1995Block_PlacesEachModelFromTheFirstRecordWhoseStemSpellsItsId()
    {
        var block = WriteDemo();
        var token = TestContext.Current.CancellationToken;
        var info = await BethesdaSceneWorkflow.InfoAsync(block, null, null, null, AmpleMemory(), token);
        Assert.Equal(ModelInfoStatus.Completed, info.Status);
        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, info.Document!.Format);

        var full = Path.GetFullPath(block);
        await using var companions = BethesdaSceneWorkflow.OpenCompanions(full, null, ClassicModelInstall.Detect(full));
        var document = DaggerfallSceneTestSupport.ReadBlock(await File.ReadAllBytesAsync(full, token),
            resolver: companions.ResolveAsync, cancellationToken: token).Document;
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.MeshUnresolved);
        using var meshes = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.MeshesKind).PayloadJson);
        var rows = meshes.RootElement.GetProperty("meshes").EnumerateArray()
            .ToDictionary(static row => row.GetProperty("requested").GetString()!, StringComparer.Ordinal);
        Assert.Equal(PlacedIds, rows.Keys.Order(StringComparer.Ordinal));
        var expectedRows = new[] { ("70506", "70506012.3D", 1), ("99800", "99800XXX.3D", 2) };
        foreach (var (requested, stored, placements) in expectedRows)
        {
            var row = rows[requested];
            Assert.True(row.GetProperty("resolved").GetBoolean(), requested + ": " + row.GetProperty("reason"));
            Assert.Equal("0/arch3d-bsa/" + stored, row.GetProperty("companion").GetString());
            Assert.Equal(placements, row.GetProperty("placements").GetInt32());
        }

        var containers = document.NativeStates.Where(static row => row.Kind == XnGineModelNativeState.ContainerKind)
            .Select(static row => JsonNode.Parse(row.PayloadJson)!)
            .Select(static payload => (Kind: payload["kind"]!.GetValue<string>(),
                Id: payload["entryId"]!.GetValue<uint>(), Name: payload["entryName"]!.GetValue<string>()))
            .OrderBy(static row => row.Id).ToList();
        (string Kind, uint Id, string Name)[] expectedContainers =
        [
            (nameof(ClassicContainerKind.ArenaFormArch3D), 70506u, "70506012.3D"),
            (nameof(ClassicContainerKind.ArenaFormArch3D), 99800u, "99800XXX.3D")
        ];
        Assert.Equal(expectedContainers, containers);
    }

    /// <summary>
    ///     The companion rule itself: a bare id resolves in an Arena-form ARCH3D.BSA (here ARENA2's, under the data
    ///     root) to the first record in file order whose five-digit stem spells it (<c>99800XXX.3D</c>, ahead of the
    ///     name-order first <c>99800ARW.3D</c>), ahead of a loose record named by the id (the location order); the
    ///     record's own name, a repeat form <c>id~k</c>, a four-digit prefix and the leading run of digits
    ///     <c>70506012</c> answer nothing; the record's facts are the Arena form with id 99800 at index 1 of 4. A
    ///     retail number-record ARCH3D.BSA answers its ids as before and nothing by a stem.
    /// </summary>
    [Fact]
    public async Task Companions_AnswerABareIdWithTheFirstArenaFormStemMatch_AndNothingElse()
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "rule")).FullName;
        var arena2 = Directory.CreateDirectory(Path.Combine(root, "ARENA2")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(arena2, "ARCH3D.BSA"), DaggerfallSoundFileTests.ArenaFormArchive(
                ("61002C0I.3D", [1], 0), ("99800XXX.3D", [2], 0), ("99800ARW.3D", [3], 0), ("70506012.3D", [4], 0)),
            TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(root, "99800"), [9], TestContext.Current.CancellationToken);
        var retail = Directory.CreateDirectory(Path.Combine(_directory, "retail")).FullName;
        File.Copy(_fixture.WriteNumberedBsa((5090, [5]), (5090, [6])), Path.Combine(retail, "ARCH3D.BSA"));

        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000000.RDB", [0]));
        var token = TestContext.Current.CancellationToken;
        var first = Assert.Single(await companions.ResolveAsync(owner, "99800", token));
        Assert.Equal("0/arena2-arch3d-bsa/99800XXX.3D", first.Reference.Path);
        Assert.Equal(2, Assert.Single(await ReadAsync(first)));
        var tail = Assert.Single(await companions.ResolveAsync(owner, "70506", token));
        Assert.Equal("0/arena2-arch3d-bsa/70506012.3D", tail.Reference.Path);
        Assert.Equal(4, Assert.Single(await ReadAsync(tail)));
        foreach (var name in new[] { "99800XXX.3D", "99800~1", "9980", "70506012" })
        {
            Assert.Empty(await companions.ResolveAsync(owner, name, token));
        }

        var facts = ClassicContainerFacts.TryQuery(companions, first.Reference);
        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.ArenaFormArch3D, facts.Kind);
        Assert.Equal(99800u, facts.EntryId);
        Assert.Equal("99800XXX.3D", facts.EntryName);
        Assert.Equal(1, facts.EntryIndex);
        Assert.Equal(4, facts.EntryCount);

        await using var numbered = ClassicModelCompanions.OpenDataRoots([retail]);
        var bare = Assert.Single(await numbered.ResolveAsync(owner, "5090", token));
        Assert.Equal(5, Assert.Single(await ReadAsync(bare)));
        var repeat = Assert.Single(await numbered.ResolveAsync(owner, "5090~1", token));
        Assert.Equal(6, Assert.Single(await ReadAsync(repeat)));
        Assert.Empty(await numbered.ResolveAsync(owner, "99800", token));
    }

    /// <summary>
    ///     A demo-shaped ARENA2 folder: ARCH3D.BSA in the Arena form (an unplaced record, the two records of id 99800
    ///     in the November demo's order, <c>99800XXX.3D</c> then <c>99800ARW.3D</c>, then <c>70506012.3D</c>) and the
    ///     loose block N0000000.RDB placing slot 0 (99800, XXX) twice and slot 1 (70506, 012) once, all in list 0, the
    ///     list a 1 x 1 block loads. Returns the block's path.
    /// </summary>
    private string WriteDemo()
    {
        var arena2 = Directory.CreateDirectory(Path.Combine(_directory, "ARENA2")).FullName;
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), DaggerfallSoundFileTests.ArenaFormArchive(
            ("61002C0I.3D", DaggerfallSceneTestSupport.SolidMesh(), 0),
            ("99800XXX.3D", DaggerfallSceneTestSupport.SolidMesh(), 0),
            ("99800ARW.3D", DaggerfallSceneTestSupport.ChiralMesh(), 0),
            ("70506012.3D", DaggerfallSceneTestSupport.SolidMesh(), 0)));
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, "99800", "XXX").Reference(1, "70506", "012");
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (512, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (0, 0, 512), (0, 0, 0), 1);
        var block = Path.Combine(arena2, "N0000000.RDB");
        File.WriteAllBytes(block, builder.Build());
        return block;
    }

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
}
