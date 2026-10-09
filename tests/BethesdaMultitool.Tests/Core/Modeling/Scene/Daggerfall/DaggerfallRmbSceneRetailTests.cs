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
///     into the document frame by <see cref="DaggerfallRmbSceneTestSupport.LegacyInDocument(Matrix4x4, int)" />) raised by
///     RE-31's 6 block units; every misc model and flat sits where the RE-26 and RE-31 rules put it, worked out here from
///     the record alone; and the counts are those of independent Python walks (receipts
///     <c>TestOutput/daggerfall-rmb-scene-reader-20261008/receipts/rmb_census.json</c>, census <c>rmb_census/1</c>, and
///     <c>TestOutput/daggerfall-rmb-re31-20261008/receipts/re31_census.json</c>; BLOCKS.BSA sha256 e6b81659...0557).
/// </summary>
/// <remarks>
///     Census values pinned (Python, 2026-10-08): 920 RMB blocks, 113 with no sub-block, 22 of those declaring nothing and
///     27 blocks placing no model or flat under RE-31's flat roles (their only flats editor markers or person flats; 22,
///     exactly those declaring nothing, since B12 draws the person objects); 9,005
///     sub-blocks; 9,982 sub-block exterior models (981 with y != 0, none meeting 1.07's lift condition, X and Z rotation 0
///     on all), 158 sub-block exterior flats (157 TEXTURE.199 markers, one an object marker; one TEXTURE.210 flat drawn, in
///     SENT7.RMB, outside its block), 9,153 misc models (4,283 with a yaw that is not a whole turn, X rotation 0 on all, Z
///     rotation non-zero on WITCAA05.RMB model 7 alone) and 11,732 misc flats (11,541 drawn, 10 of them remapped to the
///     nature archive, 116 TEXTURE.199 markers, 75 person flats; since B12 the 75 persons are drawn too, 11,616), every
///     model id in ARCH3D.BSA and every drawn sprite
///     drawable; per-block pre-pass sums (RE-31's rules, the default climate set) 12,189 distinct meshes, 2,212 flat
///     files, 4,611 sprites and 30,677 placements, per-block maxima 61, 9, 29 and 110 (before RE-31: 2,338 files, 4,760
///     sprites and 30,867 placements, when every misc flat was placed and no sub-block flat). With the ground and scenery
///     (package 2 of RE-31, the default climate set 231 dry: ground TEXTURE.302, nature TEXTURE.504): 230,137 tiles drawn
///     in 913 blocks, 5,383 left to the generated terrain, 15,040 scenery flats, no empty scene; pre-pass sums 2,212 + the
///     scenery's and the ground's = 3,975 flat files, 10,439 sprites and 46,630 placements, per-block maxima 61, 10, 31 and
///     142. With the person objects drawn (B12, 2026-10-09; read-only Python census of BLOCKS.BSA, sha256 e6b81659...0557,
///     reproducing the sums above as its control): 3,990 flat files, 10,474 sprites and 46,705 placements, the maxima
///     unchanged; the 75 persons in 15 blocks (WITCAA00..13 and SHRIAA00), factions 419..432 and 813, 27 of them
///     TEXTURE.179 #0 and #1, which FLATS.CFG flags '?' (the B5 verifier's census). The probe controls (receipt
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
    ///     assembler's raised by 6 block units within 1e-5 (linear) and 0.1 native unit (translation), with the largest
    ///     differences reported; 9,153 misc models at the RE-31 rotation and 11,616 drawn misc flats at their positions (the
    ///     75 person objects among them since B12, each with its own texture), the other misc flats without a root; the one
    ///     drawn sub-block flat at the engine's composition, the 157 sub-block markers without a root; every block's ground
    ///     (its drawable tiles, two triangles each) and scenery flats, so no empty scene (22 before RE-31, 27 under its flat
    ///     roles without the ground); the persons rows listing the 75 persons with their factions, 27 of them gated by
    ///     FLATS.CFG's '?' flag, read from ARENA2 through the companions; every mesh material drawing the set sub_145CD
    ///     picks under the default climate 231 (B5: digit 3, weather not 5), the remaps holding the nine of the B5 Daggerfall
    ///     city capture (112 to 312, 114 to 314, 126 to 326, 142 to 342, 158 to 358, 164 to 364, 169 and 69 to 369, 74 to
    ///     374); and the pre-pass sums of the census. Pins updated for RE-31 (2026-10-08) and B12 (2026-10-09).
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
            ComparePersons(document, parsed, totals, failures);
            CompareTextureVariants(document, parsed, totals, failures);
            CountBlock(document, parsed, totals, failures);
            CountGround(document, parsed, totals, failures);
            var prePass = DaggerfallRmbSceneMemory.Measure(
                [new DaggerfallRmbScenePlacedBlock(null, DaggerfallRmbSceneBlock.Parse(bytes, entry.Name), 0, 0)], true,
                cancellationToken);
            totals.AddPrePass(prePass);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(40)));
        Assert.Equal(0, spy.Calls);
        Assert.Equal((920, 375, 113, 0), (totals.Blocks, totals.OtherEntries, totals.ZeroSubBlocks, totals.EmptyScenes));
        Assert.Equal((230137, 5383, 913, 15040),
            (totals.GroundTiles, totals.TerrainTiles, totals.BlocksWithGround, totals.Scenery));
        Assert.Equal((9982, 9153, 11732, 158, 116),
            (totals.SubBlockModels, totals.MiscModels, totals.MiscFlats, totals.SubBlockFlats, totals.EditorFlats));
        Assert.Equal((11616, 10, 75, 0), (totals.DrawnMiscFlats, totals.RemappedFlats, totals.PersonFlats,
            totals.SkippedFlats));
        Assert.Equal((75, 27, 48, 15), (totals.PersonRows, totals.ParentalPersons, totals.NeverHiddenPersons,
            totals.PersonFactions.Count));
        Assert.Equal((157, 1, 1), (totals.SubBlockMarkers, totals.SubBlockObjectMarkers, totals.DrawnSubBlockFlats));
        Assert.Superset(new HashSet<(int, int)>([(112, 312), (114, 314), (126, 326), (142, 342), (158, 358), (164, 364),
            (169, 369), (69, 369), (74, 374)]), totals.TextureRemaps);
        Assert.Equal((12189, 3990, 10474, 46705),
            (totals.PrePassMeshes, totals.PrePassFlatArchives, totals.PrePassSprites, totals.PrePassPlacements));
        Assert.Equal((61, 10, 31, 142),
            (totals.MaxMeshes, totals.MaxFlatArchives, totals.MaxSprites, totals.MaxPlacements));
        Assert.True(totals.LegacyLinear <= LinearTolerance && totals.LegacyTranslation <= TranslationTolerance,
            string.Create(CultureInfo.InvariantCulture,
                $"largest difference from the legacy assembler: linear {totals.LegacyLinear}, translation {totals.LegacyTranslation}"));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"legacy comparison: {totals.SubBlockModels} sub-block models, {totals.LegacyExact} bit-identical, largest " +
            $"linear difference {totals.LegacyLinear:R}, largest translation difference {totals.LegacyTranslation:R} native units"));
    }

    /// <summary>
    ///     RESIAL07.RMB (17 sub-blocks over all four yaws), CARNAA00.RMB (no sub-block; 19 misc models, one TEXTURE.199
    ///     #10 flat) and WITCAA05.RMB (the one retail model with a Z rotation): counts, sha256 and placements pinned from the
    ///     censuses. RESIAL07 sub-block 1 (slot 3200, 1344 turned 1536) model 0 at (-32, 0, -32): engine (3168, -6, 2784)
    ///     (RE-31: 6 block units above the ground plane), document (811008, 1536, 335872), mesh turned 1536; misc model 2
    ///     (41208 at (3855, -41, -3212), yaw 1024): (986880, 10496, 822272), diag(-1, 1, -1); misc flat 0 (TEXTURE.210 #29 at
    ///     (2040, -4, -2505)): (522240, 1024, 641280). CARNAA00 misc model 0 (43604 at (1421, -53, -2322), yaw -520):
    ///     (363776, 13568, 594432) turned 1528 units; its editor flat is an editor marker (RE-31): no node, the editor layer
    ///     empty, the markers row's one entry. WITCAA05 misc model 7 (41710 at (1874, -4, -2410), B = 160, C = 8): turned
    ///     by Rz(8) Ry(-160) (A = 0) at (479744, 1024, 616960), lanes from <c>receipts/rotation_cases.json</c>; the rule
    ///     before RE-31 (Ry(-160) alone) differs. RESIAL07's ground draws its 256 tiles in 10 records of TEXTURE.302, its
    ///     north-west tile (byte 194: record 2, k = 3, scenery 0xFF) turned a quarter clockwise, UVs north-west (1, 63) / 64,
    ///     north-east (1, 1), south-west (63, 63), south-east (63, 1). FILLAA00.RMB places no model or flat but its ground
    ///     and 38 scenery flats, the first (byte 76) TEXTURE.504 record 18 at document (0, 0, 256). Pins updated for RE-31
    ///     (2026-10-08): the sub-block model's y was 0, CARNAA00's editor flat a placed billboard and FILLAA00 an empty scene.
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
            [0, 0, -1, 811008, 0, 1, 0, 1536, 1, 0, 0, 335872, 0, 0, 0, 1], 0);
        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(resial.Document, "misc/model:2").LocalTransform,
            [-1, 0, 0, 986880, 0, 1, 0, 10496, 0, 0, -1, 822272, 0, 0, 0, 1], 0);
        Assert.Equal(new Vector3(522240, 1024, 641280),
            DaggerfallRmbSceneTestSupport.Root(resial.Document, "misc/flat:0").LocalTransform.Translation);
        var ground = GroundMesh(resial.Document);
        Assert.Equal(10, ground.Primitives.Count);
        Assert.Equal(256 * 6, ground.Primitives.Sum(static primitive => primitive.Indices.Count));
        // Record 2's first quad is tile (0, 0); its corners are written north-west, north-east, south-west, south-east.
        var corner = Assert.Single(ground.Primitives, static primitive => primitive.Name == "TEXTURE.302#2")
            .Vertices.Take(4).ToList();
        Assert.Equal(
            [new Vector3(0, 0, 256), new Vector3(65536, 0, 256), new Vector3(0, 0, 65792), new Vector3(65536, 0, 65792)],
            corner.Select(static vertex => vertex.Position));
        Assert.Equal(
        [
            new Vector2(1f / 64, 63f / 64), new Vector2(1f / 64, 1f / 64), new Vector2(63f / 64, 63f / 64),
            new Vector2(63f / 64, 1f / 64)
        ], corner.Select(static vertex => vertex.TexCoord));

        var carnival = Read(archive, companions, "CARNAA00.RMB", cancellationToken);
        Assert.Equal((0, 19, 0), Placed(carnival.Document));
        Assert.Equal(13, MeshRows(carnival.Document));
        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(carnival.Document, "misc/model:0").LocalTransform,
            [-0.024541229, 0, -0.999698819, 363776, 0, 1, 0, 13568, 0.999698819, 0, -0.024541229, 594432, 0, 0, 0, 1],
            1e-6);
        var editor = Assert.Single(carnival.Document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        Assert.Empty(editor.Members);
        using (var markers = JsonDocument.Parse(Assert.Single(carnival.Document.NativeStates,
                   static row => row.Kind == DaggerfallRmbSceneNativeState.MarkersKind).PayloadJson))
        {
            var marker = Assert.Single(markers.RootElement.GetProperty("markers").EnumerateArray());
            Assert.Equal("misc/flat:0", marker.GetProperty("identity").GetString());
            Assert.Equal(10, marker.GetProperty("record").GetInt32());
        }

        var witch = Read(archive, companions, "WITCAA05.RMB", cancellationToken);
        var turned = DaggerfallRmbSceneTestSupport.Root(witch.Document, "misc/model:7").LocalTransform;
        Bs6SceneTestSupport.MatrixMatches(turned,
        [
            0.8816556334495544, 0.024541229009628296, 0.47125476598739624, 479744, -0.02164343185722828,
            0.99969881772995, -0.011568655259907246, 1024, -0.4713967442512512, 0, 0.8819212913513184, 616960, 0, 0, 0, 1
        ], 1e-6);
        Assert.True(Bs6SceneTestSupport.MaxLaneDifference(turned,
        [
            0.8819212913513184, 0, 0.4713967442512512, 479744, 0, 1, 0, 1024, -0.4713967442512512, 0, 0.8819212913513184,
            616960, 0, 0, 0, 1
        ]) > 0.01);

        var fill = Read(archive, companions, "FILLAA00.RMB", cancellationToken);
        Assert.Equal((0, 0, 0), Placed(fill.Document));
        Assert.Equal(38, fill.Document.Nodes.Count(static node =>
            node.Name.StartsWith(DaggerfallRmbSceneGround.SceneryPrefix, StringComparison.Ordinal)));
        var firstScenery = DaggerfallRmbSceneTestSupport.Root(fill.Document, "scenery:0");
        Assert.Equal(new Vector3(0, 0, 256), firstScenery.LocalTransform.Translation);
        Assert.Equal("TEXTURE.504#18",
            fill.Document.Meshes[fill.Document.Nodes[Assert.Single(firstScenery.Children)].MeshIndex!.Value].Name);
        Assert.Contains(fill.Document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.NothingPlaced);
    }

    /// <summary>
    ///     The location composition over real blocks, resolved by name from BLOCKS.BSA through the classic companions (which
    ///     look an <c>*.RMB</c> name up there since S4: without that rule no cell resolves and the read is declined). The
    ///     layout is a test fixture, NOT a Daggerfall location (no naming rule is assumed): RESIAL07 at (0, 0), CARNAA00 at
    ///     (1, 0), ALCHBM00 at (0, 1) and TVRNAS08 at (1, 1). Every placement of every cell equals the block read alone
    ///     translated by <see cref="DaggerfallRmbSceneUnits.BlockOffset" />: 72 + 19 + 38 + 31 = 160 models and flats (161
    ///     before RE-31, when CARNAA00's editor marker was a billboard) and 15 + 13 + 41 + 29 = 98 scenery flats; the one
    ///     ground placement composes to one <c>ground</c> node per cell (Shared's composer wraps each root of a placed
    ///     document, and the ground document has a root per cell), each holding the block's own ground node translated the
    ///     same way.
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

        Assert.Equal(258, placements);
        var groundRoots = location.Nodes
            .Where(static node => node.Name == DaggerfallRmbSceneGround.PlacementIdentity).ToList();
        Assert.Equal(cells.Length, groundRoots.Count);
        Assert.All(groundRoots, static root => Assert.Single(root.Children));
        for (var index = 0; index < cells.Length; index++)
        {
            var alone = Read(archive, companions, cells[index].Name, cancellationToken).Document;
            var aloneNode = Assert.Single(alone.Nodes,
                static node => node.Name == DaggerfallRmbSceneGround.NodeSuffix);
            var locationNode = DaggerfallRmbSceneTestSupport.Root(location,
                "block:" + index.ToString(CultureInfo.InvariantCulture) + "/" + DaggerfallRmbSceneGround.NodeSuffix);
            Assert.Equal(aloneNode.LocalTransform *
                         DaggerfallRmbSceneUnits.BlockOffset(cells[index].Column, cells[index].Row),
                locationNode.LocalTransform);
        }
        Assert.DoesNotContain(location.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.BlockUnresolved);
    }

    /// <summary>
    ///     ARENA2\FLATS.CFG as FALL.EXE's loader and lookup take it (B5): 214 six-line entries, 206 distinct keys and 21 flag
    ///     lines starting with '?'; the persons' textures gated as the B5 verifier's census says (TEXTURE.179 #0 and #1
    ///     '?', 179 #2 to #4 and 181 #2 listed without it; the RDB persons' 184 #6, #12 and #33 '?', 334 #14 not listed);
    ///     and 199#16, listed three times, answers its first caption, "Monster", as sub_504d8's linear search does (a table
    ///     keeping the last entry would answer "Quest item").
    /// </summary>
    [Fact]
    public void FlatsConfig_IsReadAsTheGameLoadsIt()
    {
        var (arena2, _) = Require();
        var path = Path.Combine(arena2, DaggerfallFlatsConfig.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(DaggerfallFlatsConfig.FileName));
        Assert.True(DaggerfallFlatsConfig.TryParse(File.ReadAllBytes(path), out var config, out var reason), reason);
        Assert.Equal((214, 206, 21),
            (config.Entries.Count, config.DistinctKeys, config.Entries.Count(static entry => entry.Parental)));
        (int Archive, int Record, bool Parental)[] persons =
        [
            (179, 0, true), (179, 1, true), (179, 2, false), (179, 3, false), (179, 4, false), (181, 2, false),
            (184, 6, true), (184, 12, true), (184, 33, true)
        ];
        foreach (var (archive, record, parental) in persons)
        {
            Assert.True(config.TryGet(archive, record, out var entry));
            Assert.Equal(parental, entry.Parental);
        }

        Assert.False(config.TryGet(334, 14, out _));
        Assert.True(config.TryGet(199, 16, out var first));
        Assert.Equal("Monster", first.Caption);
        Assert.Equal("Quest item", config.Entries.Last(static entry => entry.Key == ((199 << 7) | 16)).Caption);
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

    /// <summary>Whether a node name is a placement root of a block read alone (an object or a scenery flat).</summary>
    private static bool IsPlacement(string name)
    {
        return name.StartsWith(DaggerfallRmbSceneObject.SubBlockPrefix, StringComparison.Ordinal) ||
               name.StartsWith(DaggerfallRmbSceneObject.MiscPrefix, StringComparison.Ordinal) ||
               name.StartsWith(DaggerfallRmbSceneGround.SceneryPrefix, StringComparison.Ordinal);
    }

    /// <summary>The ground mesh of a block read alone: the mesh of its one ground node.</summary>
    private static SceneMesh GroundMesh(ModelDocument document)
    {
        var node = Assert.Single(document.Nodes, static node => node.Name == DaggerfallRmbSceneGround.NodeSuffix);
        return document.Meshes[node.MeshIndex!.Value];
    }

    /// <summary>
    ///     A block's ground and scenery against its bytes: a ground node when any tile is drawable (not 0xFF, record below
    ///     56), two triangles per drawable tile, and one scenery root per byte FALL.EXE draws a flat for (not 0xFF, value
    ///     1 to 32).
    /// </summary>
    private static void CountGround(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals,
        List<string> failures)
    {
        var drawable = parsed.GroundTiles.Count(static tile => tile.Raw != 0xFF && (tile.Raw & 0x3F) < 0x38);
        totals.GroundTiles += drawable;
        totals.TerrainTiles += parsed.GroundTiles.Count - drawable;
        var node = document.Nodes.FirstOrDefault(static candidate => candidate.Name == DaggerfallRmbSceneGround.NodeSuffix);
        if (drawable > 0)
        {
            totals.BlocksWithGround++;
            var triangles = node?.MeshIndex is { } mesh
                ? document.Meshes[mesh].Primitives.Sum(static primitive => primitive.Indices.Count) / 3
                : 0;
            if (triangles != 2 * drawable)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{parsed.Name}: {triangles} ground triangles for {drawable} drawable tiles"));
            }
        }
        else if (node is not null)
        {
            failures.Add(parsed.Name + ": a ground node without a drawable tile");
        }

        var scenery = parsed.GroundScenery.Count(static cell => cell.Raw != 0xFF && (cell.Raw >> 2) is >= 1 and < 0x21);
        var roots = document.Nodes.Count(static candidate =>
            candidate.Name.StartsWith(DaggerfallRmbSceneGround.SceneryPrefix, StringComparison.Ordinal));
        if (roots != scenery)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture,
                $"{parsed.Name}: {roots} scenery roots for {scenery} scenery bytes"));
        }

        totals.Scenery += roots;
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
                var expected = DaggerfallRmbSceneTestSupport.LegacyInDocument(legacy.Instances[index].Transform,
                    DaggerfallRmbSceneTestSupport.SubBlockRaise);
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
    ///     Each misc model's root against the RE-31 rule worked out here (translation 256 (x, -y, -z); linear part
    ///     Q Rz(C) Rx(A) Ry(-B) Q, cos and sin of 2 pi angle / 2048 in double), each misc flat's against its translation
    ///     alone when FALL.EXE draws it (restated here: a faction word makes a person object of the flat's own texture, drawn
    ///     unless its texture word is 0 or 0xFFFF (B5), archives 502 to 504 and 510 are remapped and drawn, texture words 0
    ///     and 0xFFFF are skipped, TEXTURE.199 is a marker) and against no root otherwise, and each sub-block flat against
    ///     the engine's composition (drawn) or no root (a marker).
    /// </summary>
    private static void CompareMiscObjects(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals,
        List<string> failures)
    {
        for (var k = 0; k < parsed.Misc3dObjects.Count; k++)
        {
            var model = parsed.Misc3dObjects[k];
            var expected = Expected(model.XRotation, model.YRotation, model.ZRotation, 256f * model.XPos,
                -256f * model.YPos, -256f * model.ZPos);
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
            totals.MiscFlats++;
            var archive = flat.TextureArchive;
            var nature = archive is 502 or 503 or 504 or 510;
            bool drawn;
            if (flat.FactionId != 0)
            {
                totals.PersonFlats++;
                drawn = flat.TextureBits is not (0 or 0xFFFF);
                var sprite = string.Create(CultureInfo.InvariantCulture,
                    $"TEXTURE.{flat.TextureArchive:D3}#{flat.TextureRecord}");
                if (drawn && DaggerfallRmbSceneTestSupport.HasNode(document, identity) &&
                    QuadName(document, identity) != sprite)
                {
                    failures.Add(parsed.Name + " " + identity + ": a person is not drawn with its own " + sprite);
                }
            }
            else if (!nature && flat.TextureBits is 0 or 0xFFFF)
            {
                totals.SkippedFlats++;
                drawn = false;
            }
            else
            {
                totals.RemappedFlats += nature ? 1 : 0;
                totals.EditorFlats += archive == 199 ? 1 : 0;
                drawn = archive != 199;
            }

            if (!drawn)
            {
                if (DaggerfallRmbSceneTestSupport.HasNode(document, identity))
                {
                    failures.Add(parsed.Name + " " + identity + ": a flat FALL.EXE does not draw has a root");
                }

                continue;
            }

            totals.DrawnMiscFlats++;
            var expected = Matrix4x4.CreateTranslation(256f * flat.XPos, -256f * flat.YPos, -256f * flat.ZPos);
            if (DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform != expected)
            {
                failures.Add(parsed.Name + " " + identity + ": not at 256 (x, -y, -z)");
            }
        }

        foreach (var sub in parsed.SubRecords)
        {
            var (s, c) = Math.SinCos(2 * Math.PI * sub.YRotation / 2048);
            for (var k = 0; k < sub.Exterior.Flats.Count; k++)
            {
                var flat = sub.Exterior.Flats[k];
                var identity = string.Create(CultureInfo.InvariantCulture, $"sub:{sub.Index}/flat:{k}");
                if (flat.TextureArchive == 199)
                {
                    totals.SubBlockMarkers++;
                    totals.SubBlockObjectMarkers += (flat.TextureBits & 0x1F) is 10 or 11 or 15 or 16 or 18 or 19 ? 1 : 0;
                    if (DaggerfallRmbSceneTestSupport.HasNode(document, identity))
                    {
                        failures.Add(parsed.Name + " " + identity + ": a sub-block marker has a root");
                    }

                    continue;
                }

                totals.DrawnSubBlockFlats++;
                var x = sub.XPos + (c * flat.XPos - s * flat.ZPos);
                var z = 4096d - sub.ZPos + (s * flat.XPos + c * flat.ZPos);
                var expected = new Vector3((float)(256 * x), (float)(-256d * (flat.YPos - 6)),
                    (float)(256 * (4096 - z)));
                var actual = DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform.Translation;
                if (Vector3.Distance(actual, expected) > TranslationTolerance)
                {
                    failures.Add(parsed.Name + " " + identity + ": not at the engine's composition");
                }
            }
        }
    }

    /// <summary>
    ///     A block's persons rows against its misc flats (B5): one entry per flat with a faction word, in order, each with
    ///     that faction, drawn, and gated by FLATS.CFG's '?' flag exactly when its texture is TEXTURE.179 #0 or #1 (the B5
    ///     verifier's census of the 75: 179#0 x 16 and 179#1 x 11 carry '?'), every other person listed without it.
    /// </summary>
    private static void ComparePersons(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals,
        List<string> failures)
    {
        var expected = parsed.MiscFlats.Select(static (flat, index) => (Flat: flat, Index: index))
            .Where(static pair => pair.Flat.FactionId != 0).ToList();
        var rows = new List<JsonElement>();
        foreach (var state in document.NativeStates.Where(static row => row.Kind == DaggerfallRmbSceneNativeState.PersonsKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            rows.AddRange(json.RootElement.GetProperty("persons").EnumerateArray().Select(static row => row.Clone()));
        }

        if (rows.Count != expected.Count)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture,
                $"{parsed.Name}: {rows.Count} person rows for {expected.Count} flats with a faction word"));
            return;
        }

        for (var k = 0; k < rows.Count; k++)
        {
            var (flat, index) = expected[k];
            var row = rows[k];
            var identity = "misc/flat:" + index.ToString(CultureInfo.InvariantCulture);
            var gate = row.GetProperty("flatsCfg").GetProperty("gate").GetString();
            var parental = flat.TextureArchive == 179 && flat.TextureRecord is 0 or 1;
            if (row.GetProperty("identity").GetString() != identity || row.GetProperty("faction").GetInt32() != flat.FactionId ||
                !row.GetProperty("drawn").GetBoolean() || gate != (parental ? "Parental" : "Never"))
            {
                failures.Add(parsed.Name + " " + identity + ": person row " + row.GetRawText());
                continue;
            }

            totals.PersonRows++;
            totals.ParentalPersons += parental ? 1 : 0;
            totals.NeverHiddenPersons += parental ? 0 : 1;
            totals.PersonFactions.Add(flat.FactionId);
        }
    }

    /// <summary>
    ///     Each mesh material of a block read under the default climate (231, digit 3, weather not 5) against the B5
    ///     verifier's transcription of sub_145CD in an exterior, restated here: s = stored set % 100 in {2, 7, 9, 12, 14, 17,
    ///     26, 35, 38, 42, 58, 61, 64, 69, 74} draws 300 + s (74 only up to record 2), every other set itself. The remapped
    ///     pairs are kept for the census, which must hold the remaps of the B5 Daggerfall city capture.
    /// </summary>
    private static void CompareTextureVariants(ModelDocument document, DaggerfallRmbBlock parsed, Totals totals,
        List<string> failures)
    {
        int[] exterior = [2, 7, 9, 12, 14, 17, 26, 35, 38, 42, 58, 61, 64, 69, 74];
        foreach (var (stored, record, drawn) in DaggerfallSceneTestSupport.MaterialArchives(document))
        {
            var s = stored % 100;
            var expected = !exterior.Contains(s) || (s == 74 && record > 2) ? stored : 300 + s;
            if (drawn != expected)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{parsed.Name}: TEXTURE.{stored:D3} record {record} draws {drawn}, not {expected}"));
            }

            if (drawn != stored)
            {
                totals.TextureRemaps.Add((stored, drawn));
            }
        }
    }

    /// <summary>The name of the quad mesh a flat's placement root holds (its sprite, <c>TEXTURE.aaa#r</c>).</summary>
    private static string QuadName(ModelDocument document, string identity)
    {
        var root = DaggerfallRmbSceneTestSupport.Root(document, identity);
        return document.Meshes[document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value].Name;
    }

    /// <summary>
    ///     The row-vector transform of Q Rz(C) Rx(A) Ry(-B) Q (Q = diag(1, -1, -1)) with a translation, each rotation the
    ///     standard right-handed one at 2,048 units per turn, worked out here in double.
    /// </summary>
    private static Matrix4x4 Expected(int a, int b, int c, float tx, float ty, float tz)
    {
        var (sa, ca) = Math.SinCos(2 * Math.PI * a / 2048);
        var (sb, cb) = Math.SinCos(2 * Math.PI * b / 2048);
        var (sc, cc) = Math.SinCos(2 * Math.PI * c / 2048);
        double[,] rx = { { 1, 0, 0 }, { 0, ca, -sa }, { 0, sa, ca } };
        double[,] ry = { { cb, 0, -sb }, { 0, 1, 0 }, { sb, 0, cb } };
        double[,] rz = { { cc, -sc, 0 }, { sc, cc, 0 }, { 0, 0, 1 } };
        var r = Multiply(rz, Multiply(rx, ry));
        double[] q = [1, -1, -1];
        var d = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                d[i, j] = q[i] * r[i, j] * q[j];
            }
        }

        return new Matrix4x4((float)d[0, 0], (float)d[1, 0], (float)d[2, 0], 0, (float)d[0, 1], (float)d[1, 1],
            (float)d[2, 1], 0, (float)d[0, 2], (float)d[1, 2], (float)d[2, 2], 0, tx, ty, tz, 1);
    }

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        var product = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                product[i, j] = a[i, 0] * b[0, j] + a[i, 1] * b[1, j] + a[i, 2] * b[2, j];
            }
        }

        return product;
    }

    /// <summary>The block's own counts: sub-block flats, empty scenes, unresolved diagnostics.</summary>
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

        totals.SubBlockFlats += parsed.SubRecords.Sum(static sub => sub.Exterior.Flats.Count);

        foreach (var code in new[]
                 {
                     DaggerfallSceneDiagnostics.MeshUnresolved, DaggerfallSceneDiagnostics.FlatUnresolved,
                     DaggerfallRmbSceneDiagnostics.GroundUnresolved
                 })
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

        public int DrawnMiscFlats { get; set; }

        public int RemappedFlats { get; set; }

        public int PersonFlats { get; set; }

        public int PersonRows { get; set; }

        public int ParentalPersons { get; set; }

        public int NeverHiddenPersons { get; set; }

        public HashSet<short> PersonFactions { get; } = [];

        public HashSet<(int, int)> TextureRemaps { get; } = [];

        public int SkippedFlats { get; set; }

        public int SubBlockMarkers { get; set; }

        public int SubBlockObjectMarkers { get; set; }

        public int DrawnSubBlockFlats { get; set; }

        public int GroundTiles { get; set; }

        public int TerrainTiles { get; set; }

        public int BlocksWithGround { get; set; }

        public int Scenery { get; set; }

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
