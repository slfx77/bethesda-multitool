using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;

/// <summary>
///     The <c>mesh</c> workflow on an Oblivion PSP pack's member models over the synthetic pack of
///     <see cref="OblivionPspClumpTestData" />: <c>mesh info</c>, <c>validate</c>, <c>dump</c> and <c>convert</c> on a pack
///     entry, the build folder with and without <c>--entry</c>, the refusal of a pack without one, the companions, the
///     memory estimate and the help text. The workflow opens the pack with the retail persistent table, which does not
///     recognize the synthetic pack: the crate binds through its member's own dictionary all the same.
/// </summary>
public sealed class OblivionPspClumpMeshWorkflowTests : IDisposable
{
    private const long MiB = 1024 * 1024;

    /// <summary>The bytes of the control's loose file (its content is never read as a model here).</summary>
    private static readonly byte[] LooseBytes = [1, 2, 3, 4];

    /// <summary>A damaged CHD: "MComprHD", header length 124 and version 5 (big-endian), and nothing more.</summary>
    private static readonly byte[] DamagedChd =
    [
        0x4D, 0x43, 0x6F, 0x6D, 0x70, 0x72, 0x48, 0x44, 0x00, 0x00, 0x00, 0x7C, 0x00, 0x00, 0x00, 0x05
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-psp-clump-mesh-").FullName;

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
    ///     <c>mesh info GR.ARC -e Box/0001.clump</c> completes: format <c>bmt.oblivionpsp.clump</c>, the crate quad's 2
    ///     faces, its one bound image, and a census of the CLUMP's five children. Wrong implementation it catches: an
    ///     inspection request without <c>resolveFidelity</c> for a member (the reader declares no pixel-free inspection, so
    ///     Shared returns Unsupported).
    /// </summary>
    [Fact]
    public async Task MeshInfo_OnAPackEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();

        var info = await BethesdaModelWorkflow.InfoAsync(OblivionPspClumpTestData.PackPath(install), "Box/0001.clump",
            null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(info.Status == ModelInfoStatus.Completed, $"Expected Completed; got {info.Status}: {info.Reason}");
        Assert.Equal("bmt.oblivionpsp.clump", info.Document!.Format);
        Assert.Equal(2, info.Document.Faces);
        Assert.Single(info.Document.Textures);
        Assert.Equal(5, info.Coverage!.TotalCount);
        Assert.Equal(0, info.ExitCode);
    }

    /// <summary>
    ///     <c>mesh validate</c> on the effect RWS's model exits 0. Wrong implementation it catches: a validation request
    ///     without <c>resolveFidelity</c> for a member (Unsupported, exit 1).
    /// </summary>
    [Fact]
    public async Task MeshValidate_OnAPackEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();

        var result = await BethesdaModelWorkflow.ValidateAsync(OblivionPspClumpTestData.PackPath(install),
            "Box/0002.rws", null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(result.Status == ModelInfoStatus.Completed,
            $"Expected Completed; got {result.Status}: {result.Reason}");
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Writers);
    }

    /// <summary>
    ///     <c>mesh dump</c> with its default Inspection purpose completes for a member and writes JSON. Wrong implementation
    ///     it catches: the Inspection purpose kept for a member (Shared refuses a reader that declares no pixel-free
    ///     inspection).
    /// </summary>
    [Fact]
    public async Task MeshDump_OnAPackEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        using var output = new MemoryStream();

        var result = await BethesdaModelWorkflow.DumpAsync(OblivionPspClumpTestData.PackPath(install), "Box/0001.clump",
            output, false, null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(result.ExitCode == 0, $"Expected exit 0; got {result.Status}: {result.Reason}");
        Assert.True(result.OutputComplete);
        Assert.True(output.Length > 0);
    }

    /// <summary>
    ///     <c>mesh convert GR.ARC &lt;dir&gt;</c> without an entry writes both of Box's models, each a GLB whose root node is
    ///     the model's label ("Crate", the wrapper name; "fx", the authoring stem). Wrong implementations it catches: a member
    ///     or a model dropped (fewer than two GLBs), and the RWS without a clump converted (a third item).
    /// </summary>
    [Fact]
    public async Task MeshConvert_WritesEveryModel()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var output = Path.Combine(_directory, "all");

        var result = await BethesdaModelWorkflow.ConvertAsync(OblivionPspClumpTestData.PackPath(install), null, output,
            new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, static item => Assert.Equal(ModelItemOutcome.Converted, item.Outcome));
        var names = new List<string>();
        foreach (var glb in Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories))
        {
            var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, Token));
            names.AddRange(model.LogicalNodes.Select(static node => node.Name));
        }

        Assert.Contains("Crate", names);
        Assert.Contains("fx", names);
    }

    /// <summary>
    ///     With an entry, the member inputs enumerate only the named member: one item and one member read; with
    ///     none, both members that read. Wrong implementation it catches: the whole pack catalogued for one entry (two
    ///     members read).
    /// </summary>
    [Fact]
    public async Task MeshConvert_WithEntryReadsOneMember()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var pack = OblivionPspClumpTestData.PackPath(install);
        await using var one = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        await using var all = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));

        var named = await InputsAsync(BethesdaModelWorkflow.MemberInputs(one, pack, "Box/0001.clump", Token));
        var every = await InputsAsync(BethesdaModelWorkflow.MemberInputs(all, pack, null, Token));

        Assert.Equal("Box/0001.clump", Assert.Single(named).Source.Reference.Path);
        Assert.True(named[0].ExplicitlyNamed);
        Assert.Equal(1, one.MembersRead);
        Assert.Equal(2, every.Count);
        Assert.Equal(2, all.MembersRead);
    }

    /// <summary>
    ///     The build folder with <c>--entry Box/0001.clump</c> converts that model; without an entry it stays the folder
    ///     batch, which holds no model a reader claims, so nothing is converted. Wrong implementation it catches: a folder
    ///     always opened as a pack (two models converted without an entry).
    /// </summary>
    [Fact]
    public async Task MeshConvert_BuildFolderNeedsEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var named = Path.Combine(_directory, "named");
        var batch = Path.Combine(_directory, "batch");

        var one = await BethesdaModelWorkflow.ConvertAsync(install.Root, "Box/0001.clump", named,
            new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(), cancellationToken: Token);
        var folder = await BethesdaModelWorkflow.ConvertAsync(install.Root, null, batch,
            new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(one.Items).Outcome);
        Assert.DoesNotContain(folder.Items, static item => item.Outcome == ModelItemOutcome.Converted);
        Assert.False(Directory.Exists(batch) &&
                     Directory.EnumerateFiles(batch, "*.glb", SearchOption.AllDirectories).Any());
    }

    /// <summary>
    ///     A pack without <c>--entry</c> is refused with what to name, and an address of no model (Box's RWS without a
    ///     clump, ordinal 4) or a member name alone is not found. Wrong implementations it catches: the pack read as a loose
    ///     file (the old "--entry applies to archive inputs only" path, or NotAModel), and the RWS without a clump served.
    /// </summary>
    [Fact]
    public async Task MeshInfo_PackWithoutEntry_SaysWhatToName()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var pack = OblivionPspClumpTestData.PackPath(install);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            BethesdaModelWorkflow.InfoAsync(pack, null, null, null, memory: AmpleMemory(), cancellationToken: Token));
        var noModel = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaModelWorkflow.InfoAsync(pack, "Box/0004.rws", null, null, memory: AmpleMemory(),
                cancellationToken: Token));
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaModelWorkflow.InfoAsync(pack, "Box", null, null, memory: AmpleMemory(), cancellationToken: Token));
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaModelWorkflow.InfoAsync(pack, "Box/00002.rws", null, null, memory: AmpleMemory(),
                cancellationToken: Token));
        var noMember = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaModelWorkflow.InfoAsync(pack, "Crate/0001.clump", null, null, memory: AmpleMemory(),
                cancellationToken: Token));

        Assert.StartsWith("An Oblivion PSP pack input needs --entry naming <member>/<NNNN>.clump or .rws.",
            refused.Message, StringComparison.Ordinal);
        Assert.Contains("Box/0004.rws", noModel.Message, StringComparison.Ordinal);
        // The message names what the member does list (Box: its two models), or that the pack lists none there.
        Assert.Contains("the member lists 2 models, the first Box/0001.clump and the last Box/0002.rws",
            noModel.Message, StringComparison.Ordinal);
        Assert.Contains("the pack lists no model under 'Crate'", noMember.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member source takes no companion source, even with an explicit data root: its textures bind through its pack.
    ///     Control: a loose model in a folder under an ancestor holding <c>textures</c> gets the Bethesda companions there.
    ///     Wrong implementation it catches: a Bethesda texture source answering for a member (its walk-up finds an ancestor's
    ///     <c>textures</c>, as <c>Sample/</c> holds one for every staged build).
    /// </summary>
    [Fact]
    public async Task NoTextureCompanions_ForAPack()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var pack = OblivionPspClumpTestData.PackPath(install);
        await using var members = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        var root = Directory.CreateDirectory(Path.Combine(_directory, "data")).FullName;
        Directory.CreateDirectory(Path.Combine(root, "textures"));
        var loose = Path.Combine(root, "meshes", "a.nif");
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        await File.WriteAllBytesAsync(loose, LooseBytes, Token);
        await using var folder = new FolderAssetSource(Path.GetDirectoryName(loose)!);

        await using var none = BethesdaModelWorkflow.OpenCompanionsFor(members, pack, null, null);
        await using var explicitNone = BethesdaModelWorkflow.OpenCompanionsFor(members, pack, [root], null);
        await using var control = BethesdaModelWorkflow.OpenCompanionsFor(folder, loose, null, null);

        Assert.Null(none);
        Assert.Null(explicitNone);
        Assert.IsType<BethesdaTextureCompanions>(control);
    }

    /// <summary>
    ///     A member item declares the 64 MiB member bound as its source and 16 MiB + 2 x 4 MiB + 512 MiB beyond it, the
    ///     evidence naming each term. Wrong implementation it catches: the NIF estimate (the served length and
    ///     256 MiB + 512 MiB).
    /// </summary>
    [Fact]
    public async Task EstimateMemory_ForAMember()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var pack = OblivionPspClumpTestData.PackPath(install);
        await using var members = OblivionPspMemberSource.Open(install.Root, OblivionPspClumpTestData.Table(install));
        var item = Assert.Single(await InputsAsync(BethesdaModelWorkflow.MemberInputs(members, pack, "Box/0001.clump",
            Token)));

        var estimate = BethesdaModelWorkflow.EstimateMemory(item);

        Assert.Equal(64 * MiB, estimate.SourceBytes);
        Assert.Equal((16 + 8 + 512) * MiB, estimate.CompanionBytes);
        Assert.Contains("64 MiB member bound", estimate.Evidence, StringComparison.Ordinal);
        Assert.Contains("16 MiB", estimate.Evidence, StringComparison.Ordinal);
        Assert.Contains("4 MiB texture admission", estimate.Evidence, StringComparison.Ordinal);
        Assert.Contains("512 MiB", estimate.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The single-input help names the pack forms beside the archives, and <c>ArchiveKinds</c>, which the census and the
    ///     scene command print, stays as it was. Wrong implementation it catches: the pack forms added to
    ///     <c>ArchiveKinds</c> (MeshClassicShellTests pins it equal).
    /// </summary>
    [Fact]
    public void Help_NamesThePack()
    {
        Assert.Contains("Oblivion PSP GR.ARC", MeshCommand.SingleInputDescription, StringComparison.Ordinal);
        Assert.Contains("<member>/<NNNN>.clump|rws", MeshCommand.SingleInputDescription, StringComparison.Ordinal);
        Assert.Contains(".bs6", MeshCommand.SingleInputDescription, StringComparison.Ordinal);
        Assert.DoesNotContain("GR.ARC", BethesdaModelWorkflow.ArchiveKinds, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A model whose atomics are all particle emitters holds no mesh: <c>mesh info</c> completes with 0 faces and
    ///     the GLB writer skips it ("No drawable geometry is selected."), writing no file. Wrong implementation it catches:
    ///     a document that draws the emitter (1 face pair, Converted).
    /// </summary>
    [Fact]
    public async Task MeshConvert_EmitterOnlyModel_IsSkipped()
    {
        using var install = OblivionPspClumpTestData.CreateSparksInstall();
        var pack = OblivionPspClumpTestData.PackPath(install);
        var output = Path.Combine(_directory, "sparks");

        var info = await BethesdaModelWorkflow.InfoAsync(pack, "Sparks/0000.clump", null, null, memory: AmpleMemory(),
            cancellationToken: Token);
        var result = await BethesdaModelWorkflow.ConvertAsync(pack, "Sparks/0000.clump", output,
            new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(info.Status == ModelInfoStatus.Completed, $"Expected Completed; got {info.Status}: {info.Reason}");
        Assert.Equal(0, info.Document!.Faces);
        Assert.Equal(ModelItemOutcome.Skipped, Assert.Single(result.Items).Outcome);
        Assert.False(Directory.Exists(output) &&
                     Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories).Any());
    }

    /// <summary>
    ///     <c>mesh fidelity</c> on a pack entry resolves the GLB writer's report. Wrong implementation it catches: the
    ///     fidelity route not reaching the member source (the pack read as a loose file: NotAModel).
    /// </summary>
    [Fact]
    public async Task MeshFidelity_OnAPackEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();

        var result = await BethesdaModelWorkflow.FidelityAsync(OblivionPspClumpTestData.PackPath(install),
            "Box/0001.clump", "glb", 1, null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(result.Status == ModelInfoStatus.Completed,
            $"Expected Completed; got {result.Status}: {result.Reason}");
        Assert.Equal("glb", Assert.Single(result.Writers).Format);
    }

    /// <summary>
    ///     <c>mesh package</c> on a pack entry writes the Blender package without running Blender. Wrong implementation
    ///     it catches: <c>PackageCoreAsync</c> refusing a member, or reading the pack as a loose file.
    /// </summary>
    [Fact]
    public async Task MeshPackage_OnAPackEntry()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        var zip = Path.Combine(_directory, "crate.zip");

        var result = await BethesdaModelWorkflow.PackageAsync(OblivionPspClumpTestData.PackPath(install),
            "Box/0001.clump", zip, 1, false, null, null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(result.Outcome == ModelItemOutcome.Converted,
            $"Expected Converted; got {result.Outcome}: {result.Reason}");
        Assert.True(File.Exists(zip));
    }

    /// <summary>
    ///     The UMD image form: the Box tree written into an ISO 9660 image (<c>OblivionPspDiscTestData.CreateDisc</c>)
    ///     reads <c>Box/0001.clump</c> as from the GR.ARC. Wrong implementation it catches: an image never opened as a
    ///     pack (the old loose-file route refuses <c>--entry</c>).
    /// </summary>
    [Fact]
    public async Task MeshInfo_OnAUmdImage()
    {
        using var install = OblivionPspClumpTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);

        var info = await BethesdaModelWorkflow.InfoAsync(disc.Image, "Box/0001.clump", null, null,
            memory: AmpleMemory(), cancellationToken: Token);

        Assert.True(info.Status == ModelInfoStatus.Completed, $"Expected Completed; got {info.Status}: {info.Reason}");
        Assert.Equal("bmt.oblivionpsp.clump", info.Document!.Format);
        Assert.Equal(2, info.Document.Faces);
    }

    /// <summary>
    ///     A disc image that holds no Oblivion PSP pack (the Brotherhood of Steel level ISO the scene tests use) is mounted
    ///     by the probe, answers null and keeps its old route: with an entry, the archive refusal it had before this
    ///     package (the image is no <c>IsArchive</c> input). Wrong implementation it catches: an image taken or refused as a
    ///     pack (the member refusal's text). Nothing throws for this valid image.
    /// </summary>
    [Fact]
    public async Task DiscImageWithoutAPack_KeepsItsRoute()
    {
        using var image = OblivionPspDiscTestData.Disc.Write("other.iso",
            BosLevelSceneDiscFixture.Build(BosLevelSceneFixture.Files()));

        await using var members = BethesdaModelWorkflow.TryOpenMembers(image.Image, null);
        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            BethesdaModelWorkflow.InfoAsync(image.Image, "Box/0001.clump", null, null, memory: AmpleMemory(),
                cancellationToken: Token));

        Assert.Null(members);
        Assert.StartsWith("--entry applies to archive inputs only", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A damaged image (a <c>.chd</c> of 16 bytes: the CHD magic, a header length and version 5, so it passes the CHD
    ///     probe and fails the mount) answers null, and <c>mesh info</c> reports for it what it reported before this
    ///     package: with an entry the archive refusal, without one the loose file's NotAModel (the old route: no archive,
    ///     so the file is probed as a model, and no reader claims these bytes). Wrong implementation it catches: a damaged
    ///     image opened or refused as a pack. The failure here is one OblivionPspWorldInstall.TryOpen already answers with
    ///     null, so this does not reach TryOpenMembers's own catch.
    /// </summary>
    [Fact]
    public async Task DamagedImage_KeepsItsRoute()
    {
        var damaged = Path.Combine(_directory, "broken.chd");
        await File.WriteAllBytesAsync(damaged, DamagedChd, Token);

        await using var members = BethesdaModelWorkflow.TryOpenMembers(damaged, null);
        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            BethesdaModelWorkflow.InfoAsync(damaged, "Box/0001.clump", null, null, memory: AmpleMemory(),
                cancellationToken: Token));
        var loose = await BethesdaModelWorkflow.InfoAsync(damaged, null, null, null, memory: AmpleMemory(),
            cancellationToken: Token);

        Assert.Null(members);
        Assert.StartsWith("--entry applies to archive inputs only", refused.Message, StringComparison.Ordinal);
        Assert.Equal(ModelInfoStatus.NotAModel, loose.Status);
    }

    private static async Task<List<ModelInputItem>> InputsAsync(IAsyncEnumerable<ModelInputItem> inputs)
    {
        var items = new List<ModelInputItem>();
        await foreach (var item in inputs)
        {
            items.Add(item);
        }

        return items;
    }

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}
