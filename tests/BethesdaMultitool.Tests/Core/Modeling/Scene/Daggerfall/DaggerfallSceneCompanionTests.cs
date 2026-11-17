using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The S3 companion lookups of <see cref="ClassicModelCompanions" />: ARCH3D object ids (ARCH3D.BSA, then ARENA2's
///     copy, then a loose record; a repeated id's later record as <c>id~k</c>), dungeon block names (BLOCKS.BSA), and the
///     ARCH3D container facts that carry a record's object id to the XnGine reader, which every other companion still
///     withholds.
/// </summary>
public sealed class DaggerfallSceneCompanionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-daggerfall-companions-").FullName;
    private readonly ClassicContainerFixture _fixture = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_directory, true);
    }

    /// <summary>
    ///     An id resolves in the root's ARCH3D.BSA before ARENA2's and before a loose record; a repeated id's first record is
    ///     the bare id and its second <c>id~1</c>; an id only ARENA2's archive holds comes from there; an id only a loose file
    ///     holds comes from the file.
    /// </summary>
    [Fact]
    public async Task ObjectIds_ResolveInArch3D_ThenArena2_ThenLoose()
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "first")).FullName;
        var arena2 = Directory.CreateDirectory(Path.Combine(root, "ARENA2")).FullName;
        File.Copy(_fixture.WriteNumberedBsa((5090, new byte[] { 1 }), (5090, new byte[] { 2 })), Path.Combine(root, "ARCH3D.BSA"));
        File.Copy(_fixture.WriteNumberedBsa((5090, new byte[] { 3 }), (77, new byte[] { 4 })), Path.Combine(arena2, "ARCH3D.BSA"));
        await File.WriteAllBytesAsync(Path.Combine(root, "77"), [5], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(root, "123"), [6], TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 1 }, await ReadAsync([root], "5090"));
        Assert.Equal(new byte[] { 2 }, await ReadAsync([root], "5090~1"));
        Assert.Equal(new byte[] { 4 }, await ReadAsync([root], "77"));
        Assert.Equal(new byte[] { 6 }, await ReadAsync([root], "123"));
    }

    /// <summary>A block name resolves in BLOCKS.BSA, then ARENA2's copy, then a loose file.</summary>
    [Fact]
    public async Task BlockNames_ResolveInBlocksBsa()
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "blocks")).FullName;
        var arena2 = Directory.CreateDirectory(Path.Combine(root, "ARENA2")).FullName;
        File.Copy(_fixture.WriteNamedBsa(("N0000002.RDB", new byte[] { 7 }, false)), Path.Combine(arena2, "BLOCKS.BSA"));
        await File.WriteAllBytesAsync(Path.Combine(root, "N0000002.RDB"), [8], TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 7 }, await ReadAsync([root], "N0000002.RDB"));
        File.Copy(_fixture.WriteNamedBsa(("N0000002.RDB", new byte[] { 9 }, false)), Path.Combine(root, "BLOCKS.BSA"));
        Assert.Equal(new byte[] { 9 }, await ReadAsync([root], "n0000002.rdb"));
    }

    /// <summary>
    ///     An ARCH3D.BSA entry answers its container facts (object id 500, numbered), a BSI.BSA entry still answers
    ///     none. The facts reach the mesh reader: through the companions the placed mesh's own header row (retargeted
    ///     into the block document) carries object id 500; read with the mesh as a plain sibling (no facts) the
    ///     same row carries no object id (the identity step is the game option in both: not an observable of
    ///     the facts, measured in the main session's build 17b). Neither read raises an unfold
    ///     diagnostic: since DF-PLANE-UV (2026-11-16) no object id decides a Daggerfall plane's UVs (FALL.EXE tests
    ///     none). Until then the unfold (500 is below 905) and its "undetermined" diagnostic were this test's
    ///     observable of the facts.
    /// </summary>
    [Fact]
    public async Task Arch3DFacts_ReachTheMeshReader_AndNothingElseGainsFacts()
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "facts")).FullName;
        File.Copy(_fixture.WriteNumberedBsa((500, DaggerfallSceneTestSupport.SolidMesh())), Path.Combine(root, "ARCH3D.BSA"));
        File.Copy(_fixture.WriteNamedBsa(("WALL.BSI", new byte[] { 1 }, false)), Path.Combine(root, "BSI.BSA"));
        await File.WriteAllBytesAsync(Path.Combine(root, "ART_PAL.COL"), DaggerfallSceneTestSupport.Palette(),
            TestContext.Current.CancellationToken);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));
        var mesh = Assert.Single(await companions.ResolveAsync(owner, "500", TestContext.Current.CancellationToken));
        var facts = ClassicContainerFacts.TryQuery(companions, mesh.Reference);
        Assert.NotNull(facts);
        Assert.Equal(500u, facts.EntryId);
        Assert.Equal(ClassicContainerKind.NumberedXnGineBsa, facts.Kind);
        var bsi = Assert.Single(await companions.ResolveAsync(owner, "WALL.BSI", TestContext.Current.CancellationToken));
        Assert.Null(ClassicContainerFacts.TryQuery(companions, bsi.Reference));

        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, "00500");
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var viaCompanions = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), resolver: companions.ResolveAsync)
            .Document;
        var withFactsHeader = XnGineModelTestSupport.Payload(viaCompanions, XnGineModelNativeState.HeaderKind);
        Assert.Equal(500u, withFactsHeader["objectId"]!.GetValue<uint>());
        Assert.DoesNotContain(viaCompanions.Diagnostics, static d => d.Code == XnGineModelDiagnostics.UnfoldApplied);
        Assert.DoesNotContain(viaCompanions.Diagnostics, static d => d.Code == XnGineModelDiagnostics.UnfoldUndetermined);
        var siblings = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["500"] = DaggerfallSceneTestSupport.SolidMesh(),
            ["ART_PAL.COL"] = DaggerfallSceneTestSupport.Palette()
        };
        var withoutFacts = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), siblings).Document;
        var noFactsHeader = XnGineModelTestSupport.Payload(withoutFacts, XnGineModelNativeState.HeaderKind);
        Assert.Null(noFactsHeader["objectId"]);
        Assert.DoesNotContain(withoutFacts.Diagnostics,
            static d => d.Code == XnGineModelDiagnostics.UnfoldUndetermined);
        Assert.DoesNotContain(withoutFacts.Diagnostics, static d => d.Code == XnGineModelDiagnostics.UnfoldApplied);
    }

    /// <summary>
    ///     Exact loose lookup filters before allocating unrelated paths, keeps issued occurrences, and observes later
    ///     additions and deletions. Missing archive and child-directory searches use the same bounded projection.
    /// </summary>
    [Fact]
    public async Task LooseLookup_FiltersNamesBeforeAllocatingPaths_AndRemainsLive()
    {
        const int unrelatedCount = 2_000;
        var suffix = new string('x', 48);
        for (var index = 0; index < unrelatedCount; index++)
        {
            File.WriteAllBytes(Path.Combine(_directory, FormattableString.Invariant($"N{index:D4}-{suffix}.dat")), []);
        }

        var selected = Path.Combine(_directory, "54321");
        File.WriteAllBytes(selected, [42]);
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));
        var token = TestContext.Current.CancellationToken;
        var warm = Assert.Single(await companions.ResolveAsync(owner, "54321", token));
        Assert.Empty(await companions.ResolveAsync(owner, "12345", token));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = companions.ResolveAsync(owner, "54321", token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(pending.IsCompletedSuccessfully);
        var match = Assert.Single(await pending);
        Assert.InRange(allocated, 0L, 256L * 1024);
        Assert.Equal(warm.Reference, match.Reference);
        Assert.Equal("0/root/54321", match.Reference.Path);
        Assert.Equal(selected, match.Entry.Provenance);
        await using (var payload = await match.OpenReadAsync(token))
        {
            Assert.Equal(42, payload.ReadByte());
            Assert.Equal(-1, payload.ReadByte());
        }

        File.WriteAllBytes(Path.Combine(_directory, "12345"), [7, 8]);
        var added = Assert.Single(await companions.ResolveAsync(owner, "12345", token));
        Assert.Equal(2L, added.Length);
        var count = 0;
        await foreach (var entry in companions.EnumerateAsync("0/root", token))
        {
            count++;
        }

        Assert.Equal(unrelatedCount + 2, count);
        File.Delete(selected);
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await using var missing = await match.OpenReadAsync(token);
        });
    }

    /// <summary>Resolves one name, reads its bytes, then releases every archive before the next assertion.</summary>
    private static async Task<byte[]> ReadAsync(IReadOnlyList<string> roots, string name)
    {
        await using var companions = ClassicModelCompanions.OpenDataRoots(roots);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("N0000002.RDB", [0]));
        var item = Assert.Single(await companions.ResolveAsync(owner, name, TestContext.Current.CancellationToken));
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output, TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}
