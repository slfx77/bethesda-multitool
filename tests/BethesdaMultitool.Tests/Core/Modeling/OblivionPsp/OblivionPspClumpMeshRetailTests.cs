using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;

/// <summary>
///     The <c>mesh</c> workflow on the member models of the six dated Oblivion PSP builds. Expected counts are Measured
///     (TestOutput/mobile-20261111/PSP-CLUMP/measure/census-&lt;date&gt;.txt, lines M1T, M6, M9 and M12, printed by
///     OblivionPspMemberCensusTool before this reader existed); the ebony arrow's triangles and images are computed in the
///     test from the served bytes with the strict clump reader, independently of the emitter.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspClumpMeshRetailTests : IDisposable
{
    /// <summary>
    ///     How many of the 50 models of the 2006-11-21 <c>Effects</c> member hold no drawn mesh (all atomics emitters).
    /// </summary>
    // Measured: the first run of this test counted 4 of the 50. Bounded by census-2006-11-21.txt
    // M6|2006-11-21|persistent emitterOnly=5, the whole persistent family: the fifth lies in another persistent stream.
    private const int EffectsEmitterOnly = 4;

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-psp-clump-retail-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     <c>mesh info &lt;2007-4-27 build folder&gt; -e Weapons/0039.clump</c> (the ebony arrow) completes as
    ///     <c>bmt.oblivionpsp.clump</c>; its faces are the stored triangles less the degenerate ones (a repeated corner, which
    ///     the emission drops), both counted here from the served CLUMP; its images are its distinct material texture names
    ///     (Ebony_Arrow01 and Ebony_Arrow02, RwClumpRetailTests), each bound in its own stream. Wrong implementations it
    ///     catches: the stored count pinned (98), and inspection without resolved fidelity (Unsupported).
    /// </summary>
    [Fact]
    public async Task MeshInfo_TheEbonyArrow()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild("2007-4-27");
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-4-27"));
        byte[] served;
        await using (var members = OblivionPspMemberSource.TryOpen(root!))
        {
            Assert.NotNull(members);
            await using var stream = await members.OpenReadAsync(new AssetReference(members.Id, "Weapons/0039.clump"),
                Token);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, Token);
            served = copy.ToArray();
        }

        var clump = RwClumpReader.TryRead(served, RwClumpNormalPolicy.AllowNonfinite, out _);
        Assert.NotNull(clump);
        var triangles = clump.Atomics.Sum(atomic => clump.Geometries[atomic.GeometryIndex].Geometry.Triangles.Count(
            static triangle => triangle.V0 != triangle.V1 && triangle.V1 != triangle.V2 && triangle.V0 != triangle.V2));
        var names = clump.Atomics.SelectMany(atomic => clump.Geometries[atomic.GeometryIndex].Materials)
            .Select(static material => material.Texture?.Name).OfType<string>()
            .Distinct(OblivionPspTextureNameComparer.Instance).Count();

        var info = await BethesdaModelWorkflow.InfoAsync(root!, "Weapons/0039.clump", null, null, memory: AmpleMemory(),
            cancellationToken: Token);

        Assert.True(info.Status == ModelInfoStatus.Completed, $"Expected Completed; got {info.Status}: {info.Reason}");
        Assert.Equal("bmt.oblivionpsp.clump", info.Document!.Format);
        Assert.Equal(2, names);
        Assert.Equal(triangles, info.Document.Faces);
        Assert.Equal(names, info.Document.Textures.Count);
    }

    /// <summary>
    ///     Over every model the member source serves in a build, the mesh registry selects the member model reader alone, and
    ///     the source serves exactly the census's models (M1T modelsTotal; M9: no other reader claims a model's bytes). Every
    ///     model builds, and the models whose built atomics draw no mesh number the census's emitter-only models (M6
    ///     emitterOnly summed over the families: 1, 6, 2, 2, 2, 3; equal Inferred: no retail model leaves an atomic
    ///     unplaced). Wrong implementations it catches: a member skipped or a
    ///     model lost by the source (fewer), the RWS without a clump served (more), a probe that another registered reader
    ///     shares (an ambiguous selection), and an emitter drawn as a mesh (fewer without a mesh).
    /// </summary>
    /// <param name="date">The build.</param>
    /// <param name="models">The census's model count of the build.</param>
    /// <param name="emitterOnly">The census's emitter-only model count of the build.</param>
    [Theory]
    [InlineData("2006-6-9", 56, 1)]
    [InlineData("2006-11-21", 449, 6)]
    [InlineData("2007-1-11", 481, 2)]
    [InlineData("2007-1-31", 510, 2)]
    [InlineData("2007-2-1", 510, 2)]
    [InlineData("2007-4-27", 147, 3)]
    public async Task ProbeClaims_AreDisjoint(string date, int models, int emitterOnly)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        var registry = BethesdaModelRegistration.CreateReaders();
        await using var members = OblivionPspMemberSource.TryOpen(root!);
        Assert.NotNull(members);
        var served = 0;
        var withoutMesh = 0;
        await foreach (var entry in members.EnumerateAsync(cancellationToken: Token))
        {
            var candidate = await ModelSourceCandidate.CreateAsync(new ModelSourceItem(members, entry), Token);
            var selection = registry.Probe(candidate, Token);
            Assert.True(selection.Kind == ModelSourceSelectionKind.Supported,
                $"{entry.Reference.Path}: {selection.Kind}");
            Assert.Equal("bmt.oblivionpsp.clump", Assert.Single(selection.Matches).Registration.FormatId);
            var read = members.BuildModel(entry.Reference.Path, Token);
            withoutMesh += read.Atomics.Any(static atomic => atomic.DrawClass.DrawsMesh) ? 0 : 1;
            served++;
        }

        Assert.Equal(models, served);
        Assert.Equal(emitterOnly, withoutMesh);
    }

    /// <summary>
    ///     Every model of the 2006-11-21 persistent stream <c>Effects</c> (50, census M12) converts on its own through
    ///     <c>mesh convert &lt;GR.ARC&gt; -e &lt;address&gt;</c>, or is Skipped when none of its atomics draws a mesh (the GLB
    ///     writer's "No drawable geometry is selected."). Wrong implementations it catches: a model a bound refuses, a
    ///     model with a mesh skipped or one without converted, and an address the workflow does not find again.
    /// </summary>
    [Fact]
    public async Task MeshConvert_OneMember()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild("2006-11-21");
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2006-11-21"));
        var pack = OblivionPspWorldInstall.FindPack(root!);
        Assert.NotNull(pack);
        var addresses = new List<string>();
        await using var classifier = OblivionPspMemberSource.TryOpen(pack);
        Assert.NotNull(classifier);
        await foreach (var entry in classifier.EnumerateAsync("Effects", Token))
        {
            addresses.Add(entry.Reference.Path);
        }

        Assert.Equal(50, addresses.Count);
        var skipped = 0;
        foreach (var address in addresses)
        {
            var drawsMesh = classifier.BuildModel(address, Token).Atomics
                .Any(static atomic => atomic.DrawClass.DrawsMesh);
            var output = Path.Combine(_directory, address.Replace('/', '_'));
            var result = await BethesdaModelWorkflow.ConvertAsync(pack, address, output,
                new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(), cancellationToken: Token);
            var item = Assert.Single(result.Items);
            var expected = drawsMesh ? ModelItemOutcome.Converted : ModelItemOutcome.Skipped;
            Assert.True(item.Outcome == expected, $"{address}: {item.Outcome} {item.Reason}");
            skipped += drawsMesh ? 0 : 1;
        }

        Assert.Equal(EffectsEmitterOnly, skipped);
    }

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}
