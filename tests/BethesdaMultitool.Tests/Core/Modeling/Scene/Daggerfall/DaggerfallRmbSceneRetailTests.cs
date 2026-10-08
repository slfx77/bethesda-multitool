using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB exterior scene reader on the retail ARENA2 (<c>RUN_BUCKET_B=1</c>): every one of the 920 RMB blocks of
///     BLOCKS.BSA is selected by the scene registry through the RMB reader alone and reads; every sub-block exterior model's
///     placement equals the legacy <c>DaggerfallBlockSceneAssembler</c>'s (the composition FALL.EXE's RE-26 settled, carried
///     into the document frame by <see cref="DaggerfallRmbSceneTestSupport.LegacyInDocument" />); every misc model and flat
///     sits where the RE-26 rules put it, worked out here from the record alone; and the counts are those of an independent
///     Python walk (receipt <c>TestOutput/daggerfall-rmb-scene-reader-20261008/receipts/rmb_census.json</c>, census
///     <c>rmb_census/1</c>, BLOCKS.BSA sha256 e6b81659...0557).
/// </summary>
/// <remarks>
///     Census values pinned (Python, 2026-10-08): 920 RMB blocks, 113 with no sub-block, 22 of those placing nothing; 9,005
///     sub-blocks; 9,982 sub-block exterior models (981 with y != 0), 158 sub-block exterior flats (157 TEXTURE.199), 9,153
///     misc models (4,283 with a yaw that is not a whole turn) and 11,732 misc flats (116 TEXTURE.199), every model id in
///     ARCH3D.BSA and every flat sprite drawable; per-block pre-pass sums 12,189 distinct meshes, 2,338 flat files, 4,760
///     sprites and 30,867 placements, per-block maxima 61, 9, 29 and 110. The probe controls (receipt
///     <c>probe_controls.json</c>): none of the 375 other BLOCKS.BSA entries is claimed.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallRmbSceneRetailTests
{
    /// <summary>The largest linear-part difference allowed against the legacy float32 transform.</summary>
    private const double LinearTolerance = 1e-5;

    /// <summary>The largest translation difference allowed against the legacy float32 transform (native units).</summary>
    private const double TranslationTolerance = 0.1;

    /// <summary>
    ///     All 920 RMB blocks: selected through the RMB reader alone (no other BLOCKS.BSA entry claimed by it), read under
    ///     Inspection with no pixel decoded and no unresolved mesh or sprite; 9,982 sub-block models equal to the legacy
    ///     assembler's within 1e-5 (linear) and 0.1 native unit (translation), with the largest differences reported;
    ///     9,153 misc models and 11,732 misc flats at the RE-26 positions; 158 sub-block flats without a root; 116 editor
    ///     flats in the editor layer; 22 empty scenes; and the pre-pass sums of the census.
    /// </summary>
    [Fact]
    public async Task AllRmbBlocks_Read_AndMatchTheLegacyAssembler()
    {
        var (arena2, blocksPath) = Require();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var archive = ArchiveReader.Open(blocksPath);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
            Bs6SceneMemory.MeshCompanionAllowance);
        var registry = BethesdaSceneRegistration.CreateReaders();
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var mesh = new XnGineTriangleMesh(1, 1f, Vector3.One,
            [new XnGineSubMesh(0, 0, [new XnGineVertex(Vector3.Zero, Vector3.UnitY, Vector2.Zero)], [0, 0, 0])]);
        var totals = new Totals();
        var failures = new List<string>();
        foreach (var entry in archive.ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = archive.ExtractBounded(entry, DaggerfallRmbSceneFormat.MaximumSourceBytes);
            var selection = registry.Probe(Candidate(entry.Name, bytes), cancellationToken);
            var claimed = selection.Matches.Any(static match => match.FormatId == DaggerfallRmbSceneFormat.FormatId);
            if (!entry.Name.EndsWith(".RMB", StringComparison.OrdinalIgnoreCase))
            {
                totals.OtherEntries++;
                if (claimed)
                {
                    failures.Add(entry.Name + ": claimed by the RMB probe");
                }

                continue;
            }

            if (selection.Kind != ModelSourceSelectionKind.Supported || selection.Matches.Count != 1 || !claimed)
            {
                failures.Add(entry.Name + ": selection " + selection.Kind);
                continue;
            }

            var document = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, codec: spy, resolver: companions.ResolveAsync,
                path: entry.Name, cancellationToken: cancellationToken).Document;
            var parsed = DaggerfallRmbBlock.Parse(bytes, entry.Name);
            CompareSubBlockModels(document, parsed, mesh, totals, failures);
            CompareMiscObjects(document, parsed, totals, failures);
            CountBlock(document, parsed, totals, failures);
            var prePass = DaggerfallRmbSceneMemory.Measure(
                [new DaggerfallRmbScenePlacedBlock(null, DaggerfallRmbSceneBlock.Parse(bytes, entry.Name), 0, 0)], true,
                cancellationToken);
            totals.AddPrePass(prePass);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.Equal(0, spy.Calls);
        Assert.Equal((920, 375, 113, 22), (totals.Blocks, totals.OtherEntries, totals.ZeroSubBlocks, totals.EmptyScenes));
        Assert.Equal((9982, 9153, 11732, 158, 116),
            (totals.SubBlockModels, totals.MiscModels, totals.MiscFlats, totals.SubBlockFlats, totals.EditorFlats));
        Assert.Equal((12189, 2338, 4760, 30867),
            (totals.PrePassMeshes, totals.PrePassFlatArchives, totals.PrePassSprites, totals.PrePassPlacements));
        Assert.Equal((61, 9, 29, 110),
            (totals.MaxMeshes, totals.MaxFlatArchives, totals.MaxSprites, totals.MaxPlacements));
        Assert.True(totals.LegacyLinear <= LinearTolerance && totals.LegacyTranslation <= TranslationTolerance,
            string.Create(CultureInfo.InvariantCulture,
                $"largest difference from the legacy assembler: linear {totals.LegacyLinear}, translation {totals.LegacyTranslation}"));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"legacy comparison: {totals.SubBlockModels} sub-block models, {totals.LegacyExact} bit-identical, largest " +
            $"linear difference {totals.LegacyLinear:R}, largest translation difference {totals.LegacyTranslation:R} native units"));
    }

    /// <summary>
    ///     RESIAL07.RMB (17 sub-blocks over all four yaws) and CARNAA00.RMB (no sub-block; 19 misc models, one TEXTURE.199
    ///     #10 flat): counts, sha256 and placements pinned from the census. RESIAL07 sub-block 1 (slot 3200, 1344 turned
    ///     1536) model 0 at (-32, 0, -32): engine (3168, 0, 2784), document (811008, 0, 335872), mesh turned 1536; misc model
    ///     2 (41208 at (3855, -41, -3212), yaw 1024): (986880, 10496, 822272), diag(-1, 1, -1); misc flat 0 (TEXTURE.210
    ///     #29 at (2040, -4, -2505)): (522240, 1024, 641280). CARNAA00 misc model 0 (43604 at (1421, -53, -2322), yaw -520):
    ///     (363776, 13568, 594432) turned 1528 units; its editor flat is the editor layer's only member. FILLAA00.RMB places
    ///     nothing and reads as an empty scene.
    /// </summary>
    [Fact]
    public async Task NamedBlocks_MatchTheCensus()
    {
        var (arena2, blocksPath) = Require();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var archive = ArchiveReader.Open(blocksPath);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
            Bs6SceneMemory.MeshCompanionAllowance);

        var resial = Read(archive, companions, "RESIAL07.RMB", cancellationToken);
        Assert.Equal("1329250b512fdaf7eb62fd338d737fdbc07d1e80cab0d9fc14d7477bf068e641",
            resial.Document.SourceProvenance!.Sha256);
        Assert.Equal((45, 10, 17), Placed(resial.Document));
        Assert.Equal(16, MeshRows(resial.Document));
        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(resial.Document, "sub:1/model:0").LocalTransform,
            [0, 0, -1, 811008, 0, 1, 0, 0, 1, 0, 0, 335872, 0, 0, 0, 1], 0);
        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(resial.Document, "misc/model:2").LocalTransform,
            [-1, 0, 0, 986880, 0, 1, 0, 10496, 0, 0, -1, 822272, 0, 0, 0, 1], 0);
        Assert.Equal(new Vector3(522240, 1024, 641280),
            DaggerfallRmbSceneTestSupport.Root(resial.Document, "misc/flat:0").LocalTransform.Translation);

        var carnival = Read(archive, companions, "CARNAA00.RMB", cancellationToken);
        Assert.Equal((0, 19, 1), Placed(carnival.Document));
        Assert.Equal(13, MeshRows(carnival.Document));
        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(carnival.Document, "misc/model:0").LocalTransform,
            [-0.024541229, 0, -0.999698819, 363776, 0, 1, 0, 13568, 0.999698819, 0, -0.024541229, 594432, 0, 0, 0, 1],
            1e-6);
        var editor = Assert.Single(carnival.Document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        var editorRoot = carnival.Document.Nodes.ToList().FindIndex(static node => node.Name == "misc/flat:0");
        Assert.Equal(new[] { editorRoot }, editor.Members);

        var fill = Read(archive, companions, "FILLAA00.RMB", cancellationToken);
        Assert.Empty(Assert.Single(fill.Document.Scenes).RootNodeIndices);
        Assert.Contains(fill.Document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.NothingPlaced);
    }

    /// <summary>
    ///     The location composition over real blocks, resolved by name from BLOCKS.BSA through the classic companions (which
    ///     look an <c>*.RMB</c> name up there since S4: without that rule no cell resolves and the read is declined). The
    ///     layout is a test fixture, NOT a Daggerfall location (no naming rule is assumed): RESIAL07 at (0, 0), CARNAA00 at
    ///     (1, 0), ALCHBM00 at (0, 1) and TVRNAS08 at (1, 1). Every placement of every cell equals the block read alone
    ///     translated by <see cref="DaggerfallRmbSceneUnits.BlockOffset" />; 72 + 20 + 38 + 31 = 161 placements.
    /// </summary>
    [Fact]
    public async Task Location_ComposesRetailBlocksResolvedFromBlocksBsa()
    {
        var (arena2, blocksPath) = Require();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var archive = ArchiveReader.Open(blocksPath);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
            Bs6SceneMemory.MeshCompanionAllowance);
        (string Name, int Column, int Row)[] cells =
            [("RESIAL07.RMB", 0, 0), ("CARNAA00.RMB", 1, 0), ("ALCHBM00.RMB", 0, 1), ("TVRNAS08.RMB", 1, 1)];
        var layout = new DaggerfallRmbSceneLayout("Fixture",
            cells.Select(static cell => new DaggerfallRmbSceneCell(cell.Name, cell.Column, cell.Row)).ToList());
        var location = DaggerfallRmbSceneTestSupport.ReadLocation(layout, new Dictionary<string, byte[]>(),
            resolver: companions.ResolveAsync, cancellationToken: cancellationToken).Document;

        var placements = 0;
        for (var index = 0; index < cells.Length; index++)
        {
            var alone = Read(archive, companions, cells[index].Name, cancellationToken).Document;
            var offset = DaggerfallRmbSceneUnits.BlockOffset(cells[index].Column, cells[index].Row);
            foreach (var root in alone.Nodes.Where(static node => IsPlacement(node.Name)))
            {
                var prefixed = "block:" + index.ToString(CultureInfo.InvariantCulture) + "/" + root.Name;
                var (linear, translation) = DaggerfallRmbSceneTestSupport.Difference(
                    DaggerfallRmbSceneTestSupport.Root(location, prefixed).LocalTransform, root.LocalTransform * offset);
                Assert.True(linear == 0 && translation == 0, prefixed);
                placements++;
            }
        }

        Assert.Equal(161, placements);
        Assert.DoesNotContain(location.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.BlockUnresolved);
    }

    private static (string Arena2, string BlocksPath) Require()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var blocks = Path.Combine(root, DaggerfallBlocksFile.FileName);
        Assert.SkipWhen(!File.Exists(blocks), RealAssetPaths.SkipMessage(DaggerfallBlocksFile.FileName));
        return (root, blocks);
    }

    private static ModelReadResult Read(ArchiveReader archive, ClassicModelCompanions companions, string name,
        CancellationToken cancellationToken)
    {
        var entry = Assert.Single(archive.ListFiles(), candidate =>
            string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
        var bytes = archive.ExtractBounded(entry, DaggerfallRmbSceneFormat.MaximumSourceBytes);
        return DaggerfallRmbSceneTestSupport.ReadBlock(bytes, resolver: companions.ResolveAsync, path: entry.Name,
            cancellationToken: cancellationToken);
    }

    private static ModelSourceCandidate Candidate(string name, byte[] bytes)
    {
        var length = Math.Min(bytes.Length, ModelSourceCandidate.MaximumProbeBytes);
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("retail", name), bytes.Length),
            bytes.AsSpan(0, length), length == bytes.Length);
    }

    /// <summary>Whether a node name is a placement root of a block read alone.</summary>
    private static bool IsPlacement(string name)
    {
        return name.StartsWith(DaggerfallRmbSceneObject.SubBlockPrefix, StringComparison.Ordinal) ||
               name.StartsWith(DaggerfallRmbSceneObject.MiscPrefix, StringComparison.Ordinal);
    }

    /// <summary>The sub-block models, misc models and misc flats a document places.</summary>
    private static (int SubBlockModels, int MiscModels, int MiscFlats) Placed(ModelDocument document)
    {
        var names = document.Nodes.Select(static node => node.Name).Where(IsPlacement).ToList();
        return (names.Count(static name => name.StartsWith(DaggerfallRmbSceneObject.SubBlockPrefix, StringComparison.Ordinal)),
            names.Count(static name => name.StartsWith("misc/model:", StringComparison.Ordinal)),
            names.Count(static name => name.StartsWith("misc/flat:", StringComparison.Ordinal)));
    }

    /// <summary>The resolved distinct meshes the scene's meshes row lists.</summary>
    private static int MeshRows(ModelDocument document)
    {
        using var meshes = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.MeshesKind).PayloadJson);
        return meshes.RootElement.GetProperty("meshes").EnumerateArray()
            .Count(static row => row.GetProperty("resolved").GetBoolean());
    }

    /// <summary>Each sub-block exterior model's root against the legacy assembler's instance in the same order.</summary>
    private static void CompareSubBlockModels(ModelDocument document, DaggerfallRmbBlock parsed, XnGineTriangleMesh mesh,
        Totals totals, List<string> failures)
    {
        var legacy = DaggerfallBlockSceneAssembler.Assemble(parsed.Name, parsed.SubRecords, _ => mesh);
        var index = 0;
        foreach (var sub in parsed.SubRecords)
        {
            for (var k = 0; k < sub.Exterior.Models.Count; k++)
            {
                var identity = string.Create(CultureInfo.InvariantCulture, $"sub:{sub.Index}/model:{k}");
                if (!DaggerfallRmbSceneTestSupport.HasNode(document, identity) || index >= legacy.Instances.Count)
                {
                    failures.Add(parsed.Name + ": no root " + identity);
                    index++;
                    continue;
                }

                var root = DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform;
                var expected = DaggerfallRmbSceneTestSupport.LegacyInDocument(legacy.Instances[index].Transform);
                var (linear, translation) = DaggerfallRmbSceneTestSupport.Difference(root, expected);
                totals.Legacy(linear, translation);
                totals.SubBlockModels++;
                index++;
            }
        }

        if (legacy.Placed != index)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture,
                $"{parsed.Name}: the legacy assembler places {legacy.Placed} models, the census walk {index}"));
        }
    }

    /// <summary>
    ///     Each misc model's root against the RE-26 rule worked out here (translation 256 (x, -y, -z); linear part
    ///     Q Ry(-yaw) Q, cos and sin of 2 pi yaw / 2048 in double) and each misc flat's against its translation alone.
    /// </summary>
    private static void CompareMiscObjects(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals,
        List<string> failures)
    {
        for (var k = 0; k < parsed.Misc3dObjects.Count; k++)
        {
            var model = parsed.Misc3dObjects[k];
            var angle = 2 * Math.PI * model.YRotation / 2048;
            var (s, c) = Math.SinCos(angle);
            var expected = new Matrix4x4((float)c, 0, (float)-s, 0, 0, 1, 0, 0, (float)s, 0, (float)c, 0,
                256f * model.XPos, -256f * model.YPos, -256f * model.ZPos, 1);
            var identity = "misc/model:" + k.ToString(CultureInfo.InvariantCulture);
            var (linear, translation) = DaggerfallRmbSceneTestSupport.Difference(
                DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform, expected);
            if (linear > LinearTolerance || translation != 0)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{parsed.Name} {identity}: linear {linear}, translation {translation}"));
            }

            totals.MiscModels++;
        }

        for (var k = 0; k < parsed.MiscFlats.Count; k++)
        {
            var flat = parsed.MiscFlats[k];
            var identity = "misc/flat:" + k.ToString(CultureInfo.InvariantCulture);
            var expected = Matrix4x4.CreateTranslation(256f * flat.XPos, -256f * flat.YPos, -256f * flat.ZPos);
            if (DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform != expected)
            {
                failures.Add(parsed.Name + " " + identity + ": not at 256 (x, -y, -z)");
            }

            totals.MiscFlats++;
            if (flat.TextureArchive == DaggerfallSceneFlats.EditorArchive)
            {
                totals.EditorFlats++;
            }
        }
    }

    /// <summary>The block's own counts: sub-block flats without roots, empty scenes, unresolved diagnostics.</summary>
    private static void CountBlock(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals, List<string> failures)
    {
        totals.Blocks++;
        if (parsed.SubRecords.Count == 0)
        {
            totals.ZeroSubBlocks++;
        }

        // Composition keeps each placed model's own scene after the composed block (the default scene).
        if (document.Scenes[document.DefaultSceneIndex].RootNodeIndices.Count == 0)
        {
            totals.EmptyScenes++;
        }

        foreach (var sub in parsed.SubRecords)
        {
            for (var k = 0; k < sub.Exterior.Flats.Count; k++)
            {
                totals.SubBlockFlats++;
                if (DaggerfallRmbSceneTestSupport.HasNode(document,
                        string.Create(CultureInfo.InvariantCulture, $"sub:{sub.Index}/flat:{k}")))
                {
                    failures.Add(parsed.Name + ": a sub-block flat was drawn");
                }
            }
        }

        foreach (var code in new[] { DaggerfallSceneDiagnostics.MeshUnresolved, DaggerfallSceneDiagnostics.FlatUnresolved })
        {
            if (document.Diagnostics.Any(diagnostic => diagnostic.Code == code))
            {
                failures.Add(parsed.Name + ": " + code);
            }
        }
    }

    /// <summary>The running totals of the all-block test.</summary>
    private sealed class Totals
    {
        public int Blocks { get; set; }

        public int OtherEntries { get; set; }

        public int ZeroSubBlocks { get; set; }

        public int EmptyScenes { get; set; }

        public int SubBlockModels { get; set; }

        public int MiscModels { get; set; }

        public int MiscFlats { get; set; }

        public int SubBlockFlats { get; set; }

        public int EditorFlats { get; set; }

        public int PrePassMeshes { get; private set; }

        public int PrePassFlatArchives { get; private set; }

        public int PrePassSprites { get; private set; }

        public int PrePassPlacements { get; private set; }

        public int MaxMeshes { get; private set; }

        public int MaxFlatArchives { get; private set; }

        public int MaxSprites { get; private set; }

        public int MaxPlacements { get; private set; }

        public double LegacyLinear { get; private set; }

        public double LegacyTranslation { get; private set; }

        public int LegacyExact { get; private set; }

        public void Legacy(double linear, double translation)
        {
            LegacyLinear = Math.Max(LegacyLinear, linear);
            LegacyTranslation = Math.Max(LegacyTranslation, translation);
            if (linear == 0 && translation == 0)
            {
                LegacyExact++;
            }
        }

        public void AddPrePass(DaggerfallScenePrePass prePass)
        {
            PrePassMeshes += prePass.DistinctMeshes;
            PrePassFlatArchives += prePass.DistinctFlatArchives;
            PrePassSprites += prePass.DistinctFlatRecords;
            PrePassPlacements += prePass.Placements;
            MaxMeshes = Math.Max(MaxMeshes, prePass.DistinctMeshes);
            MaxFlatArchives = Math.Max(MaxFlatArchives, prePass.DistinctFlatArchives);
            MaxSprites = Math.Max(MaxSprites, prePass.DistinctFlatRecords);
            MaxPlacements = Math.Max(MaxPlacements, prePass.Placements);
        }
    }
}
