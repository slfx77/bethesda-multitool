using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Units;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>
///     The model shell's classic plumbing (cut-1c plan section 7, slice 8), on synthetic archives and temp install trees:
///     <c>.bs6</c> and <c>.rob</c> inputs open as archives when their content says so; the install walk-up sets
///     <c>bmt.classic-game</c>, which reaches the XnGine identity and never a NIF read; the classic companions serve the
///     inputs the classic readers take, over the install and the input's folder; the memory estimate is per format; and
///     the census classifies its inputs by the same archive rule (follow-up F1).
/// </summary>
public sealed class BethesdaModelWorkflowClassicTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-slice8-shell-").FullName;
    private readonly ClassicContainerFixture _fixture = new();
    private readonly List<IAsyncDisposable> _owned = [];

    public void Dispose()
    {
        foreach (var owned in _owned)
        {
            owned.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        _fixture.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>
    ///     <c>.bsa</c> and <c>.ba2</c> stay archives by extension; a <c>.bs6</c> is one when it is an XnGine BSA and a
    ///     <c>.rob</c> when it is a ROB. Controls: a level <c>.bs6</c> (the <c>GNRL</c> header of DMKA.BS6), a <c>.rob</c>
    ///     of other bytes and a missing <c>.bs6</c> are not archives, and an XnGine BSA under another extension is not one
    ///     for the workflow although its content probe accepts it.
    /// </summary>
    [Fact]
    public void IsArchive_TakesBsaAndBa2ByExtension_AndBs6AndRobByTheirContent()
    {
        var bs6 = Rename(_fixture.WriteNamedBsa(("BARSTEP1.3D", XnGineTestMeshBuilder.TenByteRecord(), true)), ".bs6");
        var rob = _fixture.WriteRob(("GR_COMP", 0u, XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714)));
        var junkBsa = Write("JUNK.BSA", [1, 2, 3]);
        var level = Write("DMKA.BS6", LevelBytes());
        var notRob = Write("FAKE.ROB", Enumerable.Repeat((byte)'X', 64).ToArray());
        var renamed = Write("COPY.DAT", File.ReadAllBytes(bs6));

        Assert.True(BethesdaModelWorkflow.IsArchive(bs6));
        Assert.True(BethesdaModelWorkflow.IsArchive(rob));
        Assert.True(BethesdaModelWorkflow.IsArchive(junkBsa));
        Assert.True(BethesdaModelWorkflow.IsArchive(Path.Combine(_directory, "ABSENT.BA2")));

        Assert.False(BethesdaModelWorkflow.IsArchive(level));
        Assert.False(BethesdaModelWorkflow.IsArchive(notRob));
        Assert.False(BethesdaModelWorkflow.IsArchive(Path.Combine(_directory, "ABSENT.BS6")));
        Assert.False(BethesdaModelWorkflow.IsArchive(renamed));
        Assert.True(BethesdaModelWorkflow.IsXnGineArchive(renamed));
        Assert.False(BethesdaModelWorkflow.IsXnGineArchive(level));
    }

    /// <summary>
    ///     <c>mesh info &lt;x&gt;.bs6 -e BARSTEP1.3D</c> reads the entry through the archive, whose LZSS census makes it
    ///     Battlespire. Control: a level <c>.bs6</c> falls back to the single-file path, so <c>--entry</c> is refused and
    ///     the file itself is no model.
    /// </summary>
    [Fact]
    public async Task Info_ReadsAnEntryOfAnXnGineBs6_AndALevelBs6FallsBack()
    {
        var token = TestContext.Current.CancellationToken;
        var bs6 = Rename(_fixture.WriteNamedBsa(("BARSTEP1.3D", XnGineTestMeshBuilder.TenByteRecord(), true)), ".bs6");

        var result = await BethesdaModelWorkflow.InfoAsync(bs6, "BARSTEP1.3D", null, null, memory: AmpleMemory(),
            cancellationToken: token);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(XnGineModelFormatMetadata.FormatId, result.Document!.Format);
        Assert.Equal(ClassicModelUnits.BattlespireMetersPerUnit, result.Document.Units!.MetersPerUnit);
        Assert.StartsWith("Battlespire per container: named XnGine BSA " + Path.GetFileName(bs6),
            result.Document.Units.Evidence, StringComparison.Ordinal);

        var level = Write("DMKA.BS6", LevelBytes());
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => BethesdaModelWorkflow.InfoAsync(level,
            "BARSTEP1.3D", null, null, memory: AmpleMemory(), cancellationToken: token));
        Assert.Contains("--entry applies to archive inputs only", refused.Message, StringComparison.Ordinal);
        var loose = await BethesdaModelWorkflow.InfoAsync(level, null, null, null, memory: AmpleMemory(),
            cancellationToken: token);
        Assert.Equal(ModelInfoStatus.NotAModel, loose.Status);
    }

    /// <summary>
    ///     <c>mesh info &lt;x&gt;.rob -e GR_COMP.3D</c> reads the segment through the archive (Redguard by its container).
    ///     Control: a <c>.rob</c> that is not a ROB refuses <c>--entry</c>, through the command's exit code and message.
    /// </summary>
    [Fact]
    public async Task Info_ReadsASegmentOfARob_AndARobOfOtherBytesFallsBack()
    {
        var token = TestContext.Current.CancellationToken;
        var rob = _fixture.WriteRob(("GR_COMP", 0u, XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714)),
            ("BWAGA001", 512u, []));

        var result = await BethesdaModelWorkflow.InfoAsync(rob, "GR_COMP.3D", null, null, memory: AmpleMemory(),
            cancellationToken: token);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(ClassicModelUnits.RedguardMetersPerUnit, result.Document!.Units!.MetersPerUnit);
        Assert.StartsWith("Redguard per container: Redguard ROB " + Path.GetFileName(rob) + ", segment GR_COMP at index 0 of 2",
            result.Document.Units.Evidence, StringComparison.Ordinal);

        var notRob = Write("FAKE.ROB", Enumerable.Repeat((byte)'X', 64).ToArray());
        var error = new StringWriter();
        var exit = await MeshCommand.ExecuteInfoAsync(notRob, "GR_COMP.3D", null, false, false, new StringWriter(),
            new MemoryStream(), error, token, AmpleMemory());
        Assert.Equal(1, exit);
        Assert.Contains("--entry applies to archive inputs only", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A NIF inside a temp Daggerfall install: the walk-up finds the install, the option bag carries
    ///     <c>bmt.classic-game=Daggerfall</c> with the root as evidence and no <c>bmt.game</c>, and the NIF reads under it
    ///     (directly and through <c>mesh info</c>) with the not-established units. Control: the same value written to
    ///     <c>bmt.game</c> makes the NIF read throw.
    /// </summary>
    [Fact]
    public async Task TheInstallWalkUp_SetsTheClassicGameOption_WhichNoNifReadSees()
    {
        var token = TestContext.Current.CancellationToken;
        var root = DaggerfallInstall("dagger");
        var bytes = TwoNodes();
        var nif = Write(Path.Combine(root, "ARENA2", "model.nif"), bytes);

        var install = ClassicModelInstall.Detect(nif);
        Assert.NotNull(install);
        Assert.Equal(BethesdaGame.Daggerfall, install.Game);
        Assert.Equal(root, install.Root);
        Assert.True(install.IsXnGineGame);
        var options = BethesdaModelWorkflow.CreateAppOptions(null, classicInstall: install);
        Assert.Equal("Daggerfall", options[BethesdaModelRegistration.ClassicGameOption]);
        Assert.Equal(install.Evidence, options[BethesdaModelRegistration.ClassicGameEvidenceOption]);
        Assert.Contains(root, install.Evidence, StringComparison.Ordinal);
        Assert.False(options.ContainsKey(BethesdaModelRegistration.GameOption));

        var read = NifModelTestSupport.Read(bytes, options);
        Assert.Equal(NifModelUnits.AssumedGameEvidence, read.Document.Units!.Evidence);
        var info = await BethesdaModelWorkflow.InfoAsync(nif, null, null, null, memory: AmpleMemory(),
            cancellationToken: token);
        Assert.Equal(ModelInfoStatus.Completed, info.Status);
        Assert.Equal(NifModelUnits.AssumedGameEvidence, info.Document!.Units!.Evidence);

        var asGame = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.GameOption] = options[BethesdaModelRegistration.ClassicGameOption]
        };
        Assert.Throws<ArgumentException>(() => NifModelTestSupport.Read(bytes, asGame));
    }

    /// <summary>
    ///     An extracted ARCH3D record (8-byte plane headers, header +20 = 0, which the content alone cannot place) read
    ///     loose inside the install takes Daggerfall from the shell's install option, and an explicit <c>--game</c> wins.
    ///     Control: the same record outside any install stays Unknown.
    /// </summary>
    [Fact]
    public async Task AnExtractedRecordInAnInstall_TakesItsGameFromTheInstall_AndAnExplicitGameWins()
    {
        var token = TestContext.Current.CancellationToken;
        var root = DaggerfallInstall("dagger");
        var bytes = XnGineTestMeshBuilder.EightByteRecord();
        var record = Write(Path.Combine(root, "ARENA2", "44005"), bytes);
        var outside = Write(Path.Combine(_directory, "loose", "44005"), bytes);

        var inInstall = await BethesdaModelWorkflow.InfoAsync(record, null, null, null, memory: AmpleMemory(),
            cancellationToken: token);
        var asserted = await BethesdaModelWorkflow.InfoAsync(record, null, "redguard", null, memory: AmpleMemory(),
            cancellationToken: token);
        var loose = await BethesdaModelWorkflow.InfoAsync(outside, null, null, null, memory: AmpleMemory(),
            cancellationToken: token);

        Assert.Equal(ModelInfoStatus.Completed, inInstall.Status);
        Assert.Equal(ClassicModelUnits.DaggerfallMetersPerUnit, inInstall.Document!.Units!.MetersPerUnit);
        Assert.StartsWith("Daggerfall per install: " + BethesdaModelRegistration.ClassicGameOption +
                          "=Daggerfall (install root " + root + " (", inInstall.Document.Units.Evidence,
            StringComparison.Ordinal);
        Assert.Equal(ModelInfoStatus.Completed, asserted.Status);
        Assert.Equal(ClassicModelUnits.RedguardMetersPerUnit, asserted.Document!.Units!.MetersPerUnit);
        Assert.StartsWith("Redguard per " + BethesdaModelRegistration.GameOption + "=redguard",
            asserted.Document.Units.Evidence, StringComparison.Ordinal);
        Assert.Equal(ModelInfoStatus.Completed, loose.Status);
        Assert.Equal(SceneValueProvenance.Unknown, loose.Document!.Units!.Provenance);
        Assert.StartsWith(XnGineGameIdentity.NotEstablishedEvidence, loose.Document.Units.Evidence,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The option bag records a detected install only when no game was asserted: <c>--game</c> (any value but
    ///     <c>auto</c>) wins, and without a detection nothing classic is recorded.
    /// </summary>
    [Fact]
    public void CreateAppOptions_RecordsTheInstall_OnlyWhenNoGameIsAsserted()
    {
        var install = ClassicModelInstall.Detect(DaggerfallInstall("dagger"))!;

        var none = BethesdaModelWorkflow.CreateAppOptions(null, classicInstall: install);
        var auto = BethesdaModelWorkflow.CreateAppOptions("auto", classicInstall: install);
        var redguard = BethesdaModelWorkflow.CreateAppOptions("redguard", classicInstall: install);
        var undetected = BethesdaModelWorkflow.CreateAppOptions(null);

        Assert.Equal("Daggerfall", none[BethesdaModelRegistration.ClassicGameOption]);
        Assert.Equal("Daggerfall", auto[BethesdaModelRegistration.ClassicGameOption]);
        Assert.False(auto.ContainsKey(BethesdaModelRegistration.GameOption));
        Assert.Equal("redguard", redguard[BethesdaModelRegistration.GameOption]);
        Assert.Equal("--game redguard", redguard[BethesdaModelRegistration.GameEvidenceOption]);
        Assert.False(redguard.ContainsKey(BethesdaModelRegistration.ClassicGameOption));
        Assert.False(redguard.ContainsKey(BethesdaModelRegistration.ClassicGameEvidenceOption));
        Assert.Empty(undetected);
    }

    /// <summary>
    ///     Detection: a file inside an install and the install root itself (a directory input) find the install with its
    ///     markers; an Arena install is reported but is not an XnGine game. Control: a path outside every install finds
    ///     nothing.
    /// </summary>
    [Fact]
    public void Detect_FindsTheInstallFromAFileOrItsRoot_AndNothingOutside()
    {
        var root = DaggerfallInstall("dagger");
        var arena = ArenaInstall("arena");
        var file = Write(Path.Combine(root, "ARENA2", "44005"), XnGineTestMeshBuilder.EightByteRecord());
        var stray = Write(Path.Combine(_directory, "stray", "44005"), XnGineTestMeshBuilder.EightByteRecord());

        var fromFile = ClassicModelInstall.Detect(file);
        var fromRoot = ClassicModelInstall.Detect(root);
        var fromArena = ClassicModelInstall.Detect(Path.Combine(arena, "a.nif"));

        Assert.NotNull(fromFile);
        Assert.NotNull(fromRoot);
        Assert.Equal((BethesdaGame.Daggerfall, root), (fromFile.Game, fromFile.Root));
        Assert.Equal((BethesdaGame.Daggerfall, root), (fromRoot.Game, fromRoot.Root));
        Assert.Equal(GameProfiles.For(BethesdaGame.Daggerfall).InstallMarkers, fromFile.Markers);
        Assert.NotNull(fromArena);
        Assert.Equal(BethesdaGame.Arena, fromArena.Game);
        Assert.False(fromArena.IsXnGineGame);
        Assert.Null(ClassicModelInstall.Detect(stray));
    }

    /// <summary>
    ///     Companions (plan section 7): an input the classic readers take gets <see cref="ClassicModelCompanions" /> over
    ///     its install root and its own folder (for a loose record, exactly the roots the slice-7 oracle tests choose with
    ///     <see cref="ClassicModelCompanions.ChooseDataRoots" />), over the root itself for a directory input that IS the
    ///     install root (which the walk-up from a path's parent misses), over an explicit data root when one is given, and
    ///     over its own folder when only its content or name is classic. Controls: a NIF keeps the Bethesda rule (a
    ///     <c>textures</c> ancestor, an explicit root, else no source, so Shared's basename fallback applies), and a NIF in
    ///     an Arena install (classic, not XnGine) does too.
    /// </summary>
    [Fact]
    public void Companions_AClassicInputGetsTheClassicSource_AndANifKeepsItsOwn()
    {
        var root = DaggerfallInstall("dagger");
        var arena2 = Path.Combine(root, "ARENA2");
        var record = Write(Path.Combine(arena2, "44005"), XnGineTestMeshBuilder.EightByteRecord());
        var explicitRoot = Directory.CreateDirectory(Path.Combine(_directory, "explicit")).FullName;
        var archive = _fixture.WriteNumberedBsa((44005u, XnGineTestMeshBuilder.EightByteRecord()));
        var looseMesh = _fixture.WriteLoose("MODEL.3D", XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714));

        var inInstall = Assert.IsType<ClassicModelCompanions>(Open(record, null));
        Assert.Equal([root, arena2], inInstall.DataRoots);
        Assert.Equal(ClassicModelCompanions.ChooseDataRoots(record, null), inInstall.DataRoots);
        Assert.Equal([root], Assert.IsType<ClassicModelCompanions>(Open(root, null)).DataRoots);
        Assert.DoesNotContain(root, ClassicModelCompanions.ChooseDataRoots(root, null));
        Assert.Equal([explicitRoot], Assert.IsType<ClassicModelCompanions>(Open(record, [explicitRoot])).DataRoots);
        Assert.Equal([Path.GetDirectoryName(archive)!],
            Assert.IsType<ClassicModelCompanions>(Open(archive, null)).DataRoots);
        Assert.Equal([Path.GetDirectoryName(looseMesh)!],
            Assert.IsType<ClassicModelCompanions>(Open(looseMesh, null)).DataRoots);

        var data = Directory.CreateDirectory(Path.Combine(_directory, "fnv", "Data")).FullName;
        Directory.CreateDirectory(Path.Combine(data, "textures"));
        var nif = Write(Path.Combine(data, "meshes", "a.nif"), TwoNodes());
        var bare = Write(Path.Combine(_directory, "bare", "a.nif"), TwoNodes());
        var arenaNif = Write(Path.Combine(ArenaInstall("arena"), "a.nif"), TwoNodes());
        Assert.Equal([data], Assert.IsType<BethesdaTextureCompanions>(Open(nif, null)).DataRoots);
        Assert.Equal([explicitRoot], Assert.IsType<BethesdaTextureCompanions>(Open(bare, [explicitRoot])).DataRoots);
        Assert.Null(Open(bare, null));
        Assert.Null(Open(arenaNif, null));
    }

    /// <summary>
    ///     A Shadowkey zone takes no companion source, even below an ancestor that holds a <c>textures</c> folder (as
    ///     <c>Sample/</c> does for every staged build) and even with explicit data roots, so Shared's default resolver
    ///     finds its <c>.zcp</c> and other siblings. Control: a NIF in the same folder infers that ancestor as its Data
    ///     root, which is exactly the source that would have answered, and failed, for the zone.
    /// </summary>
    [Fact]
    public void Companions_AShadowkeyZoneKeepsItsSiblings_WhereANifInfersAnAncestorDataRoot()
    {
        var sample = Directory.CreateDirectory(Path.Combine(_directory, "sample")).FullName;
        Directory.CreateDirectory(Path.Combine(sample, "textures"));
        var apps = Path.Combine(sample, "Builds", "shadowkey", "system", "apps", "6r51");
        var zone = Write(Path.Combine(apps, "azra.zmp"), [0x5A, 0x4D, 0x50, 0x00]);
        Write(Path.Combine(apps, "azra.zcp"), [0x00]);
        var explicitRoot = Directory.CreateDirectory(Path.Combine(_directory, "explicit-zone")).FullName;

        Assert.True(BethesdaModelWorkflow.IsSiblingCompanionInput(zone));
        Assert.Null(Open(zone, null));
        Assert.Null(Open(zone, [explicitRoot]));

        var nif = Write(Path.Combine(apps, "a.nif"), TwoNodes());
        Assert.False(BethesdaModelWorkflow.IsSiblingCompanionInput(nif));
        Assert.Equal([sample], Assert.IsType<BethesdaTextureCompanions>(Open(nif, null)).DataRoots);
    }

    /// <summary>
    ///     The memory estimate is per format and names its allowance: a classic item (a <c>.3D</c> or <c>.3DC</c> name or a
    ///     numbered record, with or without its D6 suffix) declares 16 MiB when its length is unknown and the 64 MiB
    ///     classic companion allowance; a known length is kept. Controls: a NIF declares the 256 MiB bound and allowance,
    ///     and names that only resemble a numbered record (<c>5090~0</c>, <c>05090</c>) are not classic.
    /// </summary>
    [Fact]
    public void EstimateMemory_IsPerFormat_AndNamesTheClassicAllowance()
    {
        const long MiB = 1024 * 1024;
        var lzss = BethesdaModelWorkflow.EstimateMemory(Item("BARSTEP1.3D", null));
        var duplicate = BethesdaModelWorkflow.EstimateMemory(Item("5090~1", 4104));
        var actor = BethesdaModelWorkflow.EstimateMemory(Item("3dart/BMANA001.3DC", 769_244));
        var nif = BethesdaModelWorkflow.EstimateMemory(Item("meshes/a.nif", null));

        Assert.Equal(16 * MiB, lzss.SourceBytes);
        Assert.Equal((64 + 512) * MiB, lzss.CompanionBytes);
        Assert.Contains("64 MiB classic companion allowance", lzss.Evidence, StringComparison.Ordinal);
        Assert.Contains("16 MiB XnGine bound", lzss.Evidence, StringComparison.Ordinal);
        Assert.Equal(4104L, duplicate.SourceBytes);
        Assert.Equal((64 + 512) * MiB, duplicate.CompanionBytes);
        Assert.Equal(769_244L, actor.SourceBytes);
        Assert.Equal((64 + 512) * MiB, actor.CompanionBytes);

        Assert.Equal(256 * MiB, nif.SourceBytes);
        Assert.Equal((256 + 512) * MiB, nif.CompanionBytes);
        Assert.DoesNotContain("classic", nif.Evidence, StringComparison.Ordinal);
        Assert.Equal((256 + 512) * MiB, BethesdaModelWorkflow.EstimateMemory(Item("5090~0", 10)).CompanionBytes);
        Assert.Equal((256 + 512) * MiB, BethesdaModelWorkflow.EstimateMemory(Item("05090", 10)).CompanionBytes);

        Assert.Equal(XnGineModelFormatMetadata.MaximumSourceBytes, BethesdaModelWorkflow.ClassicUnknownSourceBytes);
        Assert.InRange(Redguard3DcModelFormatMetadata.MaximumSourceBytes, 1L, BethesdaModelWorkflow.ClassicUnknownSourceBytes);
        Assert.Equal(ClassicModelCompanions.CompanionAllowanceBytes, BethesdaModelWorkflow.ClassicCompanionAllowanceBytes);
    }

    /// <summary>
    ///     Follow-up F1 of the mesh census: the census classifies its inputs by the workflow's archive rule, so a
    ///     <c>.bs6</c> XnGine BSA and a ROB are archives. Control: a level <c>.bs6</c> is a loose file.
    /// </summary>
    [Fact]
    public void TheCensus_ClassifiesABs6AndARob_ByTheWorkflowsRule()
    {
        var bs6 = Rename(_fixture.WriteNamedBsa(("BARSTEP1.3D", XnGineTestMeshBuilder.TenByteRecord(), true)), ".bs6");
        var rob = _fixture.WriteRob(("GR_COMP", 0u, XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714)));
        var level = Write("DMKA.BS6", LevelBytes());

        var planned = MeshCensusWorkflow.Plan([bs6, rob, level], MeshCensusOptions.Default with { All = true });

        Assert.Equal([MeshCensusInputKind.Archive, MeshCensusInputKind.Archive, MeshCensusInputKind.File],
            planned.Select(static input => input.Kind));
    }

    /// <summary>A two-node NIF (the registration tests' fixture).</summary>
    private static byte[] TwoNodes()
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Scene Root"), [1]);
        NifModelTestSupport.AddNode(builder, -1, []);
        return builder.Build();
    }

    /// <summary>The head of a Battlespire level <c>.BS6</c> (DMKA.BS6 opens <c>GNRL 30 88 00 00</c>), padded.</summary>
    private static byte[] LevelBytes()
    {
        var bytes = new byte[72];
        "GNRL"u8.CopyTo(bytes);
        bytes[4] = 0x30;
        bytes[5] = 0x88;
        return bytes;
    }

    /// <summary>An item named <paramref name="path" /> inside a container, with an optional declared length.</summary>
    private static ModelInputItem Item(string path, long? length)
    {
        var source = new InMemoryAssetSource("memory");
        var entry = new AssetEntry(new AssetReference(source.Id, path), length);
        return ModelInputItem.ContainerEntry(new ModelSourceItem(source, entry),
            Path.Combine(Path.GetTempPath(), "container.bsa"));
    }

    /// <summary>A memory gate that always admits (64 GiB available).</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>A temp Daggerfall install root: ARENA2\ARCH3D.BSA and ARENA2\MAPS.BSA exist.</summary>
    private string DaggerfallInstall(string name)
    {
        var root = Path.Combine(_directory, name);
        Write(Path.Combine(root, "ARENA2", "ARCH3D.BSA"), [0]);
        Write(Path.Combine(root, "ARENA2", "MAPS.BSA"), [0]);
        return root;
    }

    /// <summary>A temp Arena install root: GLOBAL.BSA and TEMPLATE.DAT exist.</summary>
    private string ArenaInstall(string name)
    {
        var root = Path.Combine(_directory, name);
        Write(Path.Combine(root, "GLOBAL.BSA"), [0]);
        Write(Path.Combine(root, "TEMPLATE.DAT"), [0]);
        return root;
    }

    /// <summary>Writes a file under the temp directory (a relative path) or at an absolute path, creating its folder.</summary>
    private string Write(string path, byte[] bytes)
    {
        var full = Path.IsPathRooted(path) ? path : Path.Combine(_directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return full;
    }

    /// <summary>Renames a fixture file to another extension and returns the new path.</summary>
    private static string Rename(string path, string extension)
    {
        var renamed = Path.ChangeExtension(path, extension);
        File.Move(path, renamed);
        return renamed;
    }

    /// <summary>Opens the companion source the workflow chooses for an input; the test disposes it.</summary>
    private IModelCompanionSource? Open(string input, IReadOnlyList<string>? dataRoots)
    {
        var companions = BethesdaModelWorkflow.OpenTextureCompanions(input, dataRoots);
        if (companions is not null)
        {
            _owned.Add(companions);
        }

        return companions;
    }
}
