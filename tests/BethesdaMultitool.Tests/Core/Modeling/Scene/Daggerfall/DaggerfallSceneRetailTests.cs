using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Compares the C# Daggerfall scene documents of the retail ARENA2 with the retained independent Python walker
///     (tools/scripts/daggerfall_scene_oracle.py, version 4: FALL.EXE's Ry(-Y), the proper frame Q on both sides, only the
///     object lists FALL.EXE loads placed, and in a dungeon no 703 or 704 model placed off the grid origin, the game's grid
///     deletion, restated in the oracle from C atoi). Set BMT_DAGGERFALL_SCENE_ORACLE to the reviewed receipt it wrote with
///     <c>--all-blocks</c>, the four dungeons below and <c>--dungeon-census</c>; it holds every placement's matrix and
///     every light's document position under the true reading and the rotation-multiplied, Z-grid-not-negated,
///     mirror-omitted, Y-unnegated and per-placement-mirror readings, each object's loaded and placed flags (and a model's
///     deleted flag), and the frame-0 digest and FALL.EXE quad of every placed flat sprite (decoded by the gate-1c texture
///     oracle), never C# output. The counts pinned here are the oracle's (2026-10-09, receipt
///     <c>TestOutput/daggerfall-dungeon-70300-20261009/receipts/daggerfall_scene_oracle_v4.json</c>): 22,883 of the 22,961
///     models placed by the blocks read alone (78 sit in lists FALL.EXE never loads, and a block alone deletes nothing),
///     Privateer's Hold 365 of 365, and over every dungeon 7,214 grid deletions in 3,446 dungeons. Since B12 (2026-10-09)
///     the oracle's placed TEXTURE.199 ("editor") flats are FALL.EXE's markers (B5, read and verified): the C# scene keeps
///     each as a markers-row entry at the oracle's true translation and never as a node, and a record-10 flat outside the
///     dungeon's start slot is no marker at all; the counts derived for that from the same receipt (read-only probe,
///     2026-10-09) are pinned beside the oracle's and recomputed here from its rows.
/// </summary>
/// <remarks>
///     <para>
///         What the C# reader produced is what is compared, row by row. Every oracle object (model, flat or light) must
///         have its own C# native row (<see cref="DaggerfallSceneNativeState.PlacementsKind" />,
///         <see cref="DaggerfallSceneNativeState.FlatsKind" />, <see cref="DaggerfallSceneNativeState.LightsKind" />, keyed by
///         the dungeon slot and the object's ordinal) with the oracle's list, loaded flag, offset, position and resource
///         fields (a model's deleted flag too), and the C# rows may hold nothing more; the object, model, flat, marker and
///         light totals count those matched C# rows. A placed model or flat (loaded, resolved and not deleted) also needs its
///         identity's root with the true matrix (1e-6); a TEXTURE.199 flat the oracle places needs no root and either a
///         <see cref="DaggerfallSceneNativeState.MarkersKind" /> entry whose document position is the oracle's true
///         translation, or, for a record-10 flat outside the start slot, no entry at all; an object FALL.EXE never loads or
///         deletes must have no root, a model among them instead its node in the default-off editor layer set, named
///         unloaded:k or deleted:k in its row (owner ruling 2026-10-14; the set holds nothing else), and a light's
///         <c>documentPosition</c> must equal both the oracle's 4x4 result and the closed form 256 (x + 2048 X, -y,
///         2048 - z - 2048 Z) worked out here from the oracle row and its block's cell. A dungeon's record row must list
///         the oracle's cells, every slot resolved, with one placements row per used slot.
///     </para>
///     <para>
///         Controls: each wrong reading must disagree with the C# document on exactly the placements and lights the
///         oracle counts. The rotation-multiplied reading moves only rotated models (never a light), the mirror-omitted
///         one (the frame without its z flip, the engine's mirror image) every placement and light off the block's
///         z = 1024 plane, the Z-not-negated one exactly those in slots whose Z index is non-zero, the Y-unnegated one
///         exactly the models whose Y % 1024 != 0, and the per-placement mirror (right factor F, the representation staged
///         before the proper reader) every placed model and no flat or light, so a count check alone could not tell the
///         readings apart. A marker counts where a reading moves its document position (the oracle's readings change only
///         a TEXTURE.199 placement's translation, never its linear part); a record-10 flat with no marker counts nowhere,
///         so a dungeon's pinned counts are the oracle's minus the record-10 flats each reading moves outside the start slot
///         (Scourg Barrow 7 and 8 for the Z-not-negated and mirror-omitted readings, Wayrest 6 and 8, Tower Kingsley 2 and
///         3; worked out here from the oracle's rows as well). The lights the Z-not-negated reading moves (16, 249, 247 and 91 in the four dungeons) are what
///         make the light check reach a non-zero grid cell. The grid deletion is compared row by row through each model's
///         deleted flag, which the oracle works out from the slot text with its own C atoi (12 deleted rows in Scourg
///         Barrow, Wayrest and Tower Kingsley; none in Privateer's Hold, whose one 70300 sits in its origin block). Measured
///         on these four (receipt <c>readings_pinned_dungeons.txt</c> beside the version-4 receipt): deleting nothing,
///         deleting only at the origin, by x
///         alone (Scourg Barrow 2 of 3) or by z alone (Tower Kingsley 2 of 3) disagrees; deleting outside the start block,
///         or in unloaded lists too, cannot (every retail start block is the origin, and no unloaded 70300 lies in these
///         blocks), so the synthetic dungeon test carries those two controls.
///     </para>
///     <para>
///         Also compared: each placed flat sprite's native row against the oracle's header fields and FALL.EXE quad, with
///         the quad also worked out here (no retail flat has a 16-bit factor that wraps: 0 of the 336 sprites); the
///         memory pre-pass counts (<see cref="DaggerfallSceneMemory.Measure" />, the inputs of the admission estimate)
///         against the oracle's distinct meshes, flat files, sprites and placements; and, under Conversion, Privateer's
///         Hold's flat PNGs against the oracle's frame-0 digests and ART_PAL.COL. The 64x64 automap oracle is the RMB
///         one and does not apply to RDB blocks; what the 512-byte RDI records hold is open: none of the 32 tested 2D
///         byte-per-cell layouts separates model positions (receipt rdi_tested_layouts.txt), and no 3D layout, flat or
///         light position or Y was tried.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallSceneRetailTests
{
    private const string OracleVariable = "BMT_DAGGERFALL_SCENE_ORACLE";

    private const string OracleId = "daggerfall_scene_oracle/4";

    private const string PrivateersHold = "Daggerfall/Privateer's Hold";

    private static readonly string[] BlockReadings =
        ["rotationMultiplied", "mirrorOmitted", "yRotationUnnegated", "placementMirrored"];

    private static readonly string[] DungeonReadings =
        ["rotationMultiplied", "gridZNotNegated", "mirrorOmitted", "yRotationUnnegated", "placementMirrored"];

    /// <summary>
    ///     All 187 RDB blocks: 39,467 objects as C# rows, 22,883 of the 22,961 models placed (the 78 in lists FALL.EXE never
    ///     loads kept as native rows and placed again as the 78 members of the blocks' default-off editor layers, owner
    ///     ruling 2026-10-14; a block read alone has no grid entry, so none is deleted, the 143 loaded 70300 records
    ///     included), 7,763 flats placed and the 4,475 TEXTURE.199 flats as marker rows at the oracle's translations (a block
    ///     read alone keeps its record-10 flats too; 12,238 billboards before B12), 4,268 light rows at the oracle's
    ///     positions, every matrix the oracle's, the controls disagreeing on exactly 16,600 (rotation multiplied), 35,033
    ///     (mirror omitted), 11,338 (the Y rotation unnegated: exactly the placed models whose Y % 1024 != 0) and 22,883
    ///     (the per-placement mirror: every placed model) placements and markers and on 0, 4,214, 0 and 0 lights, 327
    ///     distinct flat sprites (the 336 placed records less TEXTURE.199's nine; 74 scaled, none wrapping), each block's
    ///     pre-pass the oracle's counts plus the editor layer's (the pre-pass still counts the markers, an upper bound), no
    ///     pixel decoded by inspection, and (B12, read-only Python census of the same BLOCKS.BSA, agreeing with the B5
    ///     verifier's receipt v22) the persons rows holding the 79 loaded flats outside TEXTURE.199 whose byte +0xA is
    ///     0x1D, all drawn, 3 of them gated by FLATS.CFG's '?' flag, 39 with a texture FLATS.CFG does not list and 37
    ///     listed without the flag.
    /// </summary>
    [Fact]
    public async Task AllRdbBlocks_MatchTheIndependentOracle()
    {
        var (arena2, oracle) = await RequireAsync();
        using (oracle)
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var blocksPath = Path.Combine(arena2, "BLOCKS.BSA");
            Assert.SkipWhen(!File.Exists(blocksPath), RealAssetPaths.SkipMessage("BLOCKS.BSA"));
            using var archive = ArchiveReader.Open(blocksPath);
            await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
                Bs6SceneMemory.MeshCompanionAllowance);
            var sprites = oracle.RootElement.GetProperty("sprites");
            var spy = new XnGineTextureTestSupport.SpyCodec();
            var totals = new Totals(BlockReadings.Length);
            var cells = new Dictionary<int, (int X, int Z, string Block)>();
            var blocks = 0;
            foreach (var expected in oracle.RootElement.GetProperty("blocks").EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = expected.GetProperty("name").GetString()!;
                var entry = Assert.Single(archive.ListFiles(), candidate =>
                    string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
                var bytes = archive.ExtractBounded(entry, DaggerfallRdbSceneFormat.MaximumSourceBytes);
                Assert.Equal(expected.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
                var document = DaggerfallSceneTestSupport.ReadBlock(bytes, codec: spy, resolver: companions.ResolveAsync,
                    cancellationToken: cancellationToken).Document;
                Assert.Equal(expected.GetProperty("sha256").GetString(), document.SourceProvenance!.Sha256);
                var rows = expected.GetProperty("placements");
                Compare(document, rows, cells, new HashSet<int>(), BlockReadings, totals, name);
                CompareSprites(document, rows, sprites, totals, name);
                CountPersons(document, totals);
                var block = DaggerfallSceneBlock.Parse(bytes, name);
                Assert.Equal(ExpectedPrePass(expected, rows, 1, 0),
                    DaggerfallSceneMemory.Measure([new DaggerfallScenePlacedBlock(null, block, 0, 0)], true,
                        cancellationToken));
                blocks++;
            }

            var summary = oracle.RootElement.GetProperty("summary");
            Assert.Equal((187, 39467, 22883, 7763, 4475, 4268),
                (blocks, totals.Objects, totals.Models, totals.Flats, totals.Markers, totals.Lights));
            Assert.Equal(0, totals.NotCreated);
            Assert.Equal(78, totals.Unloaded);
            Assert.Equal(0, totals.Deleted);
            Assert.Equal(78, totals.Editor);
            Assert.Equal(summary.GetProperty("blockObjects").GetInt32(), totals.Objects);
            Assert.Equal(Counts(summary.GetProperty("blockControlDisagreements"), BlockReadings), totals.Disagreements);
            Assert.Equal(new[] { 16600, 35033, 11338, 22883 }, totals.Disagreements);
            Assert.Equal(Counts(summary.GetProperty("blockLightControlDisagreements"), BlockReadings),
                totals.LightDisagreements);
            Assert.Equal(new[] { 0, 4214, 0, 0 }, totals.LightDisagreements);
            Assert.Equal((327, 74, 0), (totals.Sprites.Count, totals.ScaledSprites.Count, totals.FallbackSprites.Count));
            Assert.Equal(0, spy.Calls);
            Assert.Equal((79, 3, 39, 37), (totals.PersonGates.Values.Sum(), totals.PersonGates.GetValueOrDefault("Parental"),
                totals.PersonGates.GetValueOrDefault("Unlisted"), totals.PersonGates.GetValueOrDefault("Never")));
        }
    }

    /// <summary>
    ///     Whole dungeons from MAPS.BSA through the dungeon source: Privateer's Hold (5 blocks, 365 of 365 models, the
    ///     legacy export's pin; its one 70300 sits in its origin block and is kept), Scourg Barrow (22 blocks, the most;
    ///     1,431 of 1,435 models placed, one in a list FALL.EXE never loads and three 70300s deleted off the grid origin),
    ///     Wayrest (21 blocks, the most placements, one block used twice; 1,789 of 1,802, seven unloaded and six deleted)
    ///     and Tower Kingsley (13 blocks; 835 of 851, thirteen unloaded and three deleted: W0000021 at (1, -2), W0000020 at
    ///     (1, -1) and N0000056 at (1, 0), while the 70300 of its origin block W0000021 is placed), each object a C# row
    ///     matching the oracle (its deleted flag included), each placement, marker and light at the oracle's place, the
    ///     record row listing the oracle's cells, each wrong reading disagreeing on exactly the oracle's counts less the
    ///     record-10 flats outside the start slot it moves (no marker exists for them), and the dungeon's memory pre-pass
    ///     the oracle's counts. Since B12 the TEXTURE.199 flats are marker rows (Privateer's Hold 56 of its 186 placed
    ///     flats, Scourg Barrow 244 of 683 with 8 record-10 flats outside the start slot, Wayrest 255 of 708 with 8, Tower
    ///     Kingsley 181 of 348 with 3).
    /// </summary>
    /// <param name="path">The dungeon's entry path.</param>
    /// <param name="blocks">Its used slots.</param>
    /// <param name="objects">Its objects (models, flats and lights), each a C# row.</param>
    /// <param name="models">
    ///     Its placed models (every one resolves; those FALL.EXE never loads or deletes are not placed).
    /// </param>
    /// <param name="flats">Its placed flats (billboards: every flat but TEXTURE.199's).</param>
    /// <param name="markers">Its TEXTURE.199 flats kept as marker rows.</param>
    /// <param name="notCreated">Its TEXTURE.199 record-10 flats outside the start slot (no marker, no node).</param>
    /// <param name="lights">Its lights.</param>
    /// <param name="unloaded">
    ///     Its objects in lists FALL.EXE never loads (native rows, not drawn by default; the models in the editor layer).
    /// </param>
    /// <param name="deleted">
    ///     Its models FALL.EXE deletes off the grid origin (native rows, not drawn by default; in the editor layer).
    /// </param>
    /// <param name="rotationMultiplied">Placements the rotation-multiplied reading moves.</param>
    /// <param name="gridZNotNegated">Placements the Z-not-negated reading moves.</param>
    /// <param name="mirrorOmitted">Placements the mirror-omitted reading moves.</param>
    /// <param name="yRotationUnnegated">
    ///     Placements the unnegated-Y reading moves (FALL.EXE negates Y: the placed models whose Y % 1024 != 0).
    /// </param>
    /// <param name="placementMirrored">Placements the per-placement mirror moves (every placed model).</param>
    /// <param name="lightsGridZNotNegated">Lights the Z-not-negated reading moves (those in a non-zero Z cell).</param>
    /// <param name="lightsMirrorOmitted">Lights the mirror-omitted reading moves.</param>
    [Theory]
    [InlineData(PrivateersHold, 5, 622, 365, 130, 56, 0, 71, 0, 0, 280, 115, 549, 204, 365, 16, 71)]
    [InlineData("Dragontail Mountains/Scourg Barrow", 22, 2415, 1431, 439, 236, 8, 297, 1, 3, 1132, 1727, 2098, 751,
        1431, 249, 296)]
    [InlineData("Wayrest/Wayrest", 21, 2829, 1789, 453, 247, 8, 319, 7, 6, 1386, 1730, 2477, 885, 1789, 247, 314)]
    [InlineData("Wrothgarian Mountains/Tower Kingsley", 13, 1351, 835, 167, 178, 3, 152, 13, 3, 652, 705, 1173, 437,
        835, 91, 145)]
    public async Task Dungeons_MatchTheIndependentOracle(string path, int blocks, int objects, int models, int flats,
        int markers, int notCreated, int lights, int unloaded, int deleted, int rotationMultiplied, int gridZNotNegated,
        int mirrorOmitted, int yRotationUnnegated, int placementMirrored, int lightsGridZNotNegated,
        int lightsMirrorOmitted)
    {
        var (arena2, oracle) = await RequireAsync();
        using (oracle)
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var mapsPath = Path.Combine(arena2, "MAPS.BSA");
            Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
            var expected = Dungeon(oracle, path);
            await using var source = DaggerfallDungeonSource.TryOpen(mapsPath);
            Assert.NotNull(source);
            Assert.Equal(4232, source.Count);
            var record = await ReadEntryAsync(source, path);
            Assert.Equal(expected.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(record)));
            await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
                Bs6SceneMemory.MeshCompanionAllowance);
            var spy = new XnGineTextureTestSupport.SpyCodec();
            var document = DaggerfallSceneTestSupport.ReadDungeon(record, new Dictionary<string, byte[]>(), codec: spy,
                resolver: companions.ResolveAsync, cancellationToken: cancellationToken).Document;
            var cells = Cells(expected);
            var startSlots = StartSlots(expected);
            var rows = expected.GetProperty("placements");
            var totals = new Totals(DungeonReadings.Length);
            Compare(document, rows, cells, startSlots, DungeonReadings, totals, path);
            CompareSprites(document, rows, oracle.RootElement.GetProperty("sprites"), totals, path);
            CompareRecordRow(document, expected, path);

            Assert.Equal(blocks, expected.GetProperty("blocks").GetArrayLength());
            Assert.Equal(blocks,
                document.NativeStates.Count(static row => row.Kind == DaggerfallSceneNativeState.PlacementsKind));
            Assert.Equal(blocks,
                document.NativeStates.Count(static row => row.Kind == DaggerfallSceneNativeState.MarkersKind));
            Assert.Equal((objects, models, flats, markers, notCreated, lights, unloaded, deleted),
                (totals.Objects, totals.Models, totals.Flats, totals.Markers, totals.NotCreated, totals.Lights,
                    totals.Unloaded, totals.Deleted));
            Assert.Equal(expected.GetProperty("counts").GetProperty("deletedModels").GetInt32(), totals.Deleted);
            Assert.Equal(unloaded + deleted, totals.Editor);
            Assert.Equal(expected.GetProperty("counts").GetProperty("editorFlats").GetInt32(), markers + notCreated);
            Assert.Equal(new[] { rotationMultiplied, gridZNotNegated, mirrorOmitted, yRotationUnnegated, placementMirrored },
                totals.Disagreements);
            var oracleCounts = Counts(expected.GetProperty("controlDisagreements"), DungeonReadings);
            var notCreatedMoves = NotCreatedMoves(rows, startSlots, DungeonReadings);
            Assert.Equal(oracleCounts.Zip(notCreatedMoves, static (all, moved) => all - moved), totals.Disagreements);
            Assert.Equal(new[] { 0, lightsGridZNotNegated, lightsMirrorOmitted, 0, 0 }, totals.LightDisagreements);
            Assert.Equal(Counts(expected.GetProperty("lightControlDisagreements"), DungeonReadings),
                totals.LightDisagreements);
            Assert.Equal(DrawnSprites(rows).Count, totals.Sprites.Count);
            Assert.Equal(0, spy.Calls);

            Assert.True(DaggerfallDungeonRecord.TryParse(record, out var parsed, out var reason), reason);
            var owner = new ModelSourceItem(source, new AssetEntry(new AssetReference(source.Id, path), record.Length));
            var placed = DaggerfallSceneBlocks.Place(owner, parsed, companions.ResolveAsync, cancellationToken).Placed;
            Assert.Equal(blocks, placed.Count);
            var distinctBlocks = cells.Values.Select(static cell => cell.Block).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var blockBytes = distinctBlocks.Sum(name => BlockLength(oracle, name));
            Assert.Equal(ExpectedPrePass(expected, rows, distinctBlocks.Count, blockBytes),
                DaggerfallSceneMemory.Measure(placed, false, cancellationToken));
        }
    }

    /// <summary>
    ///     Privateer's Hold read for conversion: every flat sprite it places (33, the oracle's 41 placed records less its
    ///     eight TEXTURE.199 markers, which are no billboards since B12) is bound to an image whose PNG indices are
    ///     the gate-1c texture oracle's frame 0 byte for byte, whose PLTE is ART_PAL.COL's 768 RGB bytes, which carries the
    ///     index-0 tRNS chunk, and whose Original is the record's exact byte range; a single-frame record has a standard
    ///     payload and a multi-frame one a frame-0 derivation; every other image (a placed mesh's texture) carries no tRNS;
    ///     and no flat is left untextured. This is the retail pixel and PNG path the inspection reads never take.
    /// </summary>
    [Fact]
    public async Task PrivateersHold_ConvertsFlatPixelsAsTheTextureOracleDecodesThem()
    {
        var (arena2, oracle) = await RequireAsync();
        using (oracle)
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var mapsPath = Path.Combine(arena2, "MAPS.BSA");
            Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
            var expected = Dungeon(oracle, PrivateersHold);
            await using var source = DaggerfallDungeonSource.TryOpen(mapsPath);
            Assert.NotNull(source);
            var record = await ReadEntryAsync(source, PrivateersHold);
            await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
                Bs6SceneMemory.MeshCompanionAllowance);
            var spy = new XnGineTextureTestSupport.SpyCodec();
            var document = DaggerfallSceneTestSupport.ReadDungeon(record, new Dictionary<string, byte[]>(),
                ModelReadPurpose.Conversion, spy, companions.ResolveAsync, cancellationToken: cancellationToken).Document;

            var sprites = oracle.RootElement.GetProperty("sprites");
            var plte = oracle.RootElement.GetProperty("palette").GetProperty("plteSha256").GetString();
            var flatImages = new Dictionary<int, string>();
            foreach (var row in expected.GetProperty("placements").EnumerateArray())
            {
                if (row.GetProperty("type").GetString() != "flat" || !row.GetProperty("placed").GetBoolean() ||
                    row.GetProperty("editor").GetBoolean())
                {
                    continue;
                }

                var name = SpriteName(row.GetProperty("archive").GetInt32(), row.GetProperty("record").GetInt32());
                var root = DaggerfallSceneTestSupport.Root(document, Identity(row, DaggerfallSceneComposition.FlatPrefix));
                var mesh = document.Meshes[document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value];
                var material = document.Materials[Assert.Single(mesh.Primitives).MaterialIndex!.Value];
                var image = material.Texture!.Value.ImageIndex;
                Assert.Equal(name, document.Images[image].Name);
                Assert.Equal(name, flatImages.GetValueOrDefault(image, name));
                flatImages[image] = name;
            }

            Assert.Equal(DrawnSprites(expected.GetProperty("placements")).Count, flatImages.Values.Distinct().Count());
            Assert.Equal(33, flatImages.Values.Distinct().Count());
            for (var index = 0; index < document.Images.Count; index++)
            {
                var imageSource = document.Images[index].Source!;
                var png = imageSource.StandardPayload?.Payload.CopyContent() ??
                          imageSource.Derivation?.Payload?.CopyContent();
                if (!flatImages.TryGetValue(index, out var spriteName))
                {
                    Assert.True(png is null || !XnGineTextureTestSupport.HasTransparency(png),
                        document.Images[index].Name + ": a mesh texture PNG carries tRNS");
                    continue;
                }

                var sprite = sprites.GetProperty(spriteName);
                Assert.NotNull(png);
                Assert.Equal(sprite.GetProperty("frames").GetInt32() == 1, imageSource.StandardPayload is not null);
                Assert.Equal(sprite.GetProperty("frames").GetInt32() > 1, imageSource.Derivation?.Payload is not null);
                Assert.Equal(sprite.GetProperty("frame0Sha256").GetString(),
                    Sha256(XnGineTextureTestSupport.Indices(png)));
                Assert.Equal(plte, Sha256(XnGineTextureTestSupport.Plte(png)));
                Assert.True(XnGineTextureTestSupport.HasTransparency(png), spriteName + ": no tRNS");
                Assert.Equal(sprite.GetProperty("original").GetProperty("sha256").GetString(),
                    imageSource.Original!.Sha256);
            }

            Assert.DoesNotContain(document.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.SpriteUntextured);
            Assert.True(spy.TextureDecodes >= flatImages.Count, "the flats' records were not decoded");
        }
    }

    /// <summary>
    ///     Privateer's Hold's meshes draw the TEXTURE sets FALL.EXE drew in the B5 capture: CLIMATE.PAK holds 231 at the
    ///     dungeon's origin and sub_1478f's table for location 50050 is 23, 22, 19, 22, 20 (the captured words), so every
    ///     plane stored in the wall sets 120, 122 and 124 draws 22, 19 and 20, and the capture's other remaps, 74 to 374 and
    ///     168 to 368, are present; every (stored, drawn) pair of the scene obeys the B5 verifier's transcription of
    ///     sub_145CD (restated here) for a dungeon of digit 3 and that table.
    /// </summary>
    [Fact]
    public async Task PrivateersHold_WallsDrawTheSetsTheGameDrew()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var mapsPath = Path.Combine(arena2, "MAPS.BSA");
        Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var source = DaggerfallDungeonSource.TryOpen(mapsPath);
        Assert.NotNull(source);
        var record = await ReadEntryAsync(source, PrivateersHold);
        await using var companions = ClassicModelCompanions.OpenDataRoots([arena2],
            Bs6SceneMemory.MeshCompanionAllowance);
        var document = DaggerfallSceneTestSupport.ReadDungeon(record, new Dictionary<string, byte[]>(),
            resolver: companions.ResolveAsync, cancellationToken: cancellationToken).Document;

        using (var meshes = JsonDocument.Parse(Assert.Single(document.NativeStates,
                   static row => row.Kind == DaggerfallSceneNativeState.MeshesKind).PayloadJson))
        {
            var variants = meshes.RootElement.GetProperty("textureVariants");
            Assert.Equal(("Dungeon", 231, 3), (variants.GetProperty("environment").GetString(),
                variants.GetProperty("climate").GetInt32(), variants.GetProperty("digit").GetInt32()));
            Assert.Equal([23, 22, 19, 22, 20],
                variants.GetProperty("table").EnumerateArray().Select(static word => word.GetInt32()));
        }

        var materials = DaggerfallSceneTestSupport.MaterialArchives(document);
        var pairs = materials.Select(static row => (row.Stored, row.Drawn)).Distinct().ToList();
        Assert.Superset(new HashSet<(int, int)>([(120, 22), (122, 19), (124, 20), (74, 374), (168, 368)]),
            pairs.ToHashSet());
        Assert.All(materials.Where(static row => row.Stored is 120 or 122 or 124),
            static row => Assert.Equal(row.Stored switch { 120 => 22, 122 => 19, _ => 20 }, row.Drawn));
        int[] table = [23, 22, 19, 22, 20];
        Assert.All(materials, row => Assert.Equal(DungeonRule(row.Stored, row.Record, 3, table), row.Drawn));
    }

    /// <summary>
    ///     The B5 verifier's transcription of sub_145CD in a dungeon (environment 3), restated: s = 74 draws digit x 100 + 74
    ///     up to record 2 and is kept above; 119, 120, 122, 123 and 124 take the table; 168 draws digit x 100 + 68.
    /// </summary>
    private static int DungeonRule(int archive, int record, int digit, int[] table)
    {
        if (archive % 100 == 74)
        {
            return record > 2 ? archive : digit * 100 + 74;
        }

        int[] sets = [119, 120, 122, 123, 124];
        var index = Array.IndexOf(sets, archive);
        if (index >= 0)
        {
            return table[index];
        }

        return archive == 168 ? digit * 100 + 68 : archive;
    }

    /// <summary>
    ///     The shell reads Privateer's Hold straight from the retail MAPS.BSA (the dungeon container, the companion-aware
    ///     estimate, the registry): a completed 3D dungeon whose editor layer is empty, its 56 TEXTURE.199 flats being marker
    ///     rows since B12 (they were the layer's 56 members before) and FALL.EXE keeping all 365 of its models (the layer's
    ///     members since 2026-10-14 are the models the game does not keep).
    /// </summary>
    [Fact]
    public async Task Shell_ReadsPrivateersHoldFromMapsBsa()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var mapsPath = Path.Combine(arena2, "MAPS.BSA");
        Assert.SkipWhen(!File.Exists(mapsPath), RealAssetPaths.SkipMessage("MAPS.BSA"));
        var result = await BethesdaSceneWorkflow.InfoAsync(mapsPath, PrivateersHold, "daggerfall", null,
            new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(DaggerfallDungeonSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal(SceneDimension.ThreeD, BethesdaSceneWorkflow.DescribeDimension(result));
        Assert.Empty(Assert.Single(result.Document.Layers,
            static layer => layer.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor)).Members);
    }

    /// <summary>Resolves the retail ARENA2 and the oracle receipt, or skips.</summary>
    private static async Task<(string Arena2, JsonDocument Oracle)> RequireAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var oraclePath = Environment.GetEnvironmentVariable(OracleVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(oraclePath) || !File.Exists(oraclePath),
            "Set " + OracleVariable + " to the reviewed independent daggerfall_scene_oracle receipt (version 4).");
        var oracle = JsonDocument.Parse(await File.ReadAllBytesAsync(oraclePath, TestContext.Current.CancellationToken));
        Assert.Equal(OracleId, oracle.RootElement.GetProperty("oracle").GetString());
        return (arena2, oracle);
    }

    /// <summary>The oracle's entry for one dungeon path.</summary>
    private static JsonElement Dungeon(JsonDocument oracle, string path)
    {
        return Assert.Single(oracle.RootElement.GetProperty("dungeons").EnumerateArray(),
            dungeon => dungeon.GetProperty("path").GetString() == path);
    }

    /// <summary>The whole bytes of one dungeon entry.</summary>
    private static async Task<byte[]> ReadEntryAsync(DaggerfallDungeonSource source, string path)
    {
        await using var stream = await source.OpenReadAsync(new AssetReference(source.Id, path),
            TestContext.Current.CancellationToken);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
        return copy.ToArray();
    }

    /// <summary>The slots whose MAPS.BSA grid entry carries the start flag, from the oracle's cells.</summary>
    private static HashSet<int> StartSlots(JsonElement dungeon)
    {
        return dungeon.GetProperty("blocks").EnumerateArray().Where(static cell => cell.GetProperty("start").GetBoolean())
            .Select(static cell => cell.GetProperty("slot").GetInt32()).ToHashSet();
    }

    /// <summary>
    ///     Whether an oracle flat row is a TEXTURE.199 record-10 flat outside a start slot, which FALL.EXE creates no object
    ///     for (B5); restated here from the oracle's row (record &amp; 0x1F, the engine's dispatch) and cells.
    /// </summary>
    private static bool IsNotCreated(JsonElement row, IReadOnlySet<int> startSlots)
    {
        return row.TryGetProperty("blockSlot", out var slot) && row.GetProperty("editor").GetBoolean() &&
               (row.GetProperty("record").GetInt32() & 0x1F) == 10 && !startSlots.Contains(slot.GetInt32());
    }

    /// <summary>
    ///     Per reading, the placed record-10 flats outside a start slot whose oracle matrix the reading moves: those the
    ///     oracle counts and the C# scene cannot (no marker exists for them).
    /// </summary>
    private static int[] NotCreatedMoves(JsonElement rows, IReadOnlySet<int> startSlots, string[] readings)
    {
        var moved = new int[readings.Length];
        foreach (var row in rows.EnumerateArray())
        {
            if (row.GetProperty("type").GetString() != "flat" || !row.GetProperty("placed").GetBoolean() ||
                !IsNotCreated(row, startSlots))
            {
                continue;
            }

            var matrices = row.GetProperty("matrix");
            var truth = Numbers(matrices.GetProperty("true"));
            for (var reading = 0; reading < readings.Length; reading++)
            {
                if (Differs(truth, Numbers(matrices.GetProperty(readings[reading]))))
                {
                    moved[reading]++;
                }
            }
        }

        return moved;
    }

    /// <summary>The distinct (archive, record) sprites of the oracle's placed flats that are no TEXTURE.199 marker.</summary>
    private static HashSet<string> DrawnSprites(JsonElement rows)
    {
        return rows.EnumerateArray()
            .Where(static row => row.GetProperty("type").GetString() == "flat" && row.GetProperty("placed").GetBoolean() &&
                                 !row.GetProperty("editor").GetBoolean())
            .Select(static row => SpriteName(row.GetProperty("archive").GetInt32(), row.GetProperty("record").GetInt32()))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The translation lanes of one of the oracle's row-major 4 x 4 matrices (its fourth column).</summary>
    private static double[] Translation(double[] matrix)
    {
        return [matrix[3], matrix[7], matrix[11]];
    }

    /// <summary>The document's marker entries (every placed block's markers row) by slot (-1 alone) and ordinal.</summary>
    private static Dictionary<(int Slot, int Ordinal), JsonElement> MarkerEntries(ModelDocument document)
    {
        var markers = new Dictionary<(int Slot, int Ordinal), JsonElement>();
        foreach (var state in document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.MarkersKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var root = json.RootElement.Clone();
            var slotValue = root.GetProperty("slot");
            var slot = slotValue.ValueKind == JsonValueKind.Null ? -1 : slotValue.GetInt32();
            foreach (var marker in root.GetProperty("markers").EnumerateArray())
            {
                markers.Add((slot, marker.GetProperty("ordinal").GetInt32()), marker);
            }
        }

        return markers;
    }

    /// <summary>The oracle's cells of a dungeon, by slot.</summary>
    private static Dictionary<int, (int X, int Z, string Block)> Cells(JsonElement dungeon)
    {
        var cells = new Dictionary<int, (int X, int Z, string Block)>();
        foreach (var cell in dungeon.GetProperty("blocks").EnumerateArray())
        {
            Assert.True(cell.GetProperty("resolved").GetBoolean());
            cells.Add(cell.GetProperty("slot").GetInt32(), (cell.GetProperty("x").GetInt32(),
                cell.GetProperty("z").GetInt32(), cell.GetProperty("block").GetString()!));
        }

        return cells;
    }

    /// <summary>The length of one block record, from the oracle's all-blocks table.</summary>
    private static long BlockLength(JsonDocument oracle, string name)
    {
        return Assert.Single(oracle.RootElement.GetProperty("blocks").EnumerateArray(),
            block => string.Equals(block.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase))
            .GetProperty("length").GetInt64();
    }

    /// <summary>
    ///     The pre-pass the oracle's counts imply for a block or dungeon entry: distinct numbered meshes, flat TEXTURE files
    ///     and sprites, and model plus flat placements, over the objects FALL.EXE loads, plus (owner ruling 2026-10-14) the
    ///     models it does not keep, never loaded or deleted, which the scene places in the default-off editor layer: each
    ///     one more placement, its id one more distinct mesh where no placed model names it (the oracle's distinct meshes
    ///     count only placed ones, which is checked against its rows first). The pre-pass counts every numbered id and every
    ///     loaded flat and the oracle only the placed ones, so the entry must resolve everything (retail does: 22,961 of
    ///     22,961 models, 12,238 of 12,238 flats), which is asserted rather than assumed.
    /// </summary>
    private static DaggerfallScenePrePass ExpectedPrePass(JsonElement entry, JsonElement rows, int blocks, long blockBytes)
    {
        var counts = entry.GetProperty("counts");
        Assert.Equal(counts.GetProperty("models").GetInt32(), counts.GetProperty("modelsResolved").GetInt32());
        Assert.Equal(counts.GetProperty("flats").GetInt32(), counts.GetProperty("flatsResolved").GetInt32());
        var archives = rows.EnumerateArray().Where(static row => row.GetProperty("type").GetString() == "flat" &&
                                                                 row.GetProperty("loaded").GetBoolean())
            .Select(static row => row.GetProperty("archive").GetInt32()).Distinct().Count();
        var models = rows.EnumerateArray().Where(static row => row.GetProperty("type").GetString() == "model").ToList();
        var placedIds = models.Where(static row => row.GetProperty("placed").GetBoolean())
            .Select(static row => OptionalId(row.GetProperty("modelId"))).OfType<uint>().ToHashSet();
        Assert.Equal(entry.GetProperty("distinctMeshes").GetInt32(), placedIds.Count);
        var editorIds = models.Where(static row => !row.GetProperty("loaded").GetBoolean() ||
                                                   row.GetProperty("deleted").GetBoolean())
            .Select(static row => OptionalId(row.GetProperty("modelId"))).OfType<uint>().ToList();
        return new DaggerfallScenePrePass(blocks, blockBytes, placedIds.Union(editorIds).Count(), archives,
            entry.GetProperty("distinctFlatTextures").GetInt32(),
            counts.GetProperty("modelsPlaced").GetInt32() + counts.GetProperty("flatsPlaced").GetInt32() +
            editorIds.Count);
    }

    /// <summary>
    ///     Checks every oracle object against the C# document (see the type remarks): its own native row, its root and
    ///     true matrix when placed, no root when not, a TEXTURE.199 flat's marker entry at the oracle's true translation (or
    ///     none, for a record-10 flat outside a start slot), the light's document position, and the wrong readings counted
    ///     where they differ from what the C# reader produced by more than 1e-4.
    /// </summary>
    private static void Compare(ModelDocument document, JsonElement rows,
        Dictionary<int, (int X, int Z, string Block)> cells, IReadOnlySet<int> startSlots,
        string[] readings, Totals totals, string label)
    {
        var culture = CultureInfo.InvariantCulture;
        var roots = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < document.Nodes.Count; index++)
        {
            var name = document.Nodes[index].Name;
            if (name.Contains(DaggerfallSceneComposition.ObjectPrefix, StringComparison.Ordinal) ||
                name.Contains(DaggerfallSceneComposition.FlatPrefix, StringComparison.Ordinal))
            {
                roots.Add(name, index);
            }
        }

        var native = NativeObjects(document);
        var markers = MarkerEntries(document);
        var editor = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        Assert.False(editor.DefaultOn);
        var editorNodes = editor.Members.Select(index => document.Nodes[index].Name).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(editor.Members.Count, editorNodes.Count);
        var placed = 0;
        var matched = 0;
        var markersMatched = 0;
        var editorMatched = 0;
        foreach (var row in rows.EnumerateArray())
        {
            var type = row.GetProperty("type").GetString()!;
            var slot = row.TryGetProperty("blockSlot", out var blockSlot) ? blockSlot.GetInt32() : -1;
            var ordinal = row.GetProperty("ordinal").GetInt32();
            var where = string.Create(culture, $"{label}: slot {slot}, object {ordinal} ({type})");
            Assert.True(native.TryGetValue((slot, ordinal), out var actual), where + ": no C# row");
            Assert.Equal(type, actual.Type);
            Assert.Equal(row.GetProperty("list").GetInt32(), actual.Row.GetProperty("list").GetInt32());
            Assert.Equal(row.GetProperty("loaded").GetBoolean(), actual.Row.GetProperty("loaded").GetBoolean());
            if (!row.GetProperty("loaded").GetBoolean())
            {
                totals.Unloaded++;
            }
            Assert.Equal(row.GetProperty("offset").GetInt32(), actual.Row.GetProperty("offset").GetInt32());
            Assert.Equal(Integers(row.GetProperty("position")), Integers(actual.Row.GetProperty("position")));
            var cell = slot < 0 ? (X: 0, Z: 0) : (cells[slot].X, cells[slot].Z);
            Assert.Equal(new[] { cell.X, cell.Z }, Integers(actual.Grid));
            matched++;
            totals.Objects++;
            if (type == "light")
            {
                CompareLight(row, actual.Row, cell, readings, totals, where);
                continue;
            }

            var placedRow = row.GetProperty("placed").GetBoolean();
            if (type == "model")
            {
                Assert.Equal(row.GetProperty("slot").GetInt32(), actual.Row.GetProperty("slot").GetInt32());
                Assert.Equal(Integers(row.GetProperty("rotation")), Integers(actual.Row.GetProperty("rotation")));
                Assert.Equal(OptionalId(row.GetProperty("modelId")), OptionalId(actual.Row.GetProperty("id")));
                Assert.True(row.GetProperty("deleted").GetBoolean() == actual.Row.GetProperty("deleted").GetBoolean(),
                    where + ": deleted");
                if (row.GetProperty("deleted").GetBoolean())
                {
                    totals.Deleted++;
                }

                // Owner ruling 2026-10-14: a model FALL.EXE does not keep places again in the default-off editor layer,
                // named unloaded:k (a list the game never loads) or deleted:k (off the grid origin); every other model
                // has no editor placement.
                var editorIdentity = actual.Row.GetProperty("editorIdentity");
                if (!row.GetProperty("loaded").GetBoolean() || row.GetProperty("deleted").GetBoolean())
                {
                    var expectedEditor = Identity(row, row.GetProperty("loaded").GetBoolean()
                        ? DaggerfallSceneComposition.DeletedPrefix
                        : DaggerfallSceneComposition.UnloadedPrefix);
                    Assert.Equal(expectedEditor, editorIdentity.GetString());
                    Assert.Contains(expectedEditor, editorNodes);
                    editorMatched++;
                    totals.Editor++;
                }
                else
                {
                    Assert.Equal(JsonValueKind.Null, editorIdentity.ValueKind);
                }
            }
            else
            {
                Assert.Equal(row.GetProperty("archive").GetInt32(), actual.Row.GetProperty("archive").GetInt32());
                Assert.Equal(row.GetProperty("record").GetInt32(), actual.Row.GetProperty("record").GetInt32());
                Assert.Equal(row.GetProperty("editor").GetBoolean(), actual.Row.GetProperty("editor").GetBoolean());
            }

            var identity = Identity(row,
                type == "model" ? DaggerfallSceneComposition.ObjectPrefix : DaggerfallSceneComposition.FlatPrefix);
            if (!placedRow || (type == "flat" && row.GetProperty("editor").GetBoolean()))
            {
                Assert.False(roots.ContainsKey(identity), where);
                Assert.Equal(JsonValueKind.Null, actual.Row.GetProperty("identity").ValueKind);
                if (placedRow && CompareMarker(row, markers, startSlots, readings, totals, where))
                {
                    markersMatched++;
                }

                continue;
            }

            Assert.Equal(identity, actual.Row.GetProperty("identity").GetString());
            Assert.True(roots.TryGetValue(identity, out var index), where + ": no root " + identity);
            placed++;
            var node = document.Nodes[index];
            var matrices = row.GetProperty("matrix");
            Bs6SceneTestSupport.MatrixMatches(node.LocalTransform, Numbers(matrices.GetProperty("true")));
            var lanes = Bs6SceneTestSupport.ColumnRows(node.LocalTransform);
            for (var reading = 0; reading < readings.Length; reading++)
            {
                if (Differs(lanes, Numbers(matrices.GetProperty(readings[reading]))))
                {
                    totals.Disagreements[reading]++;
                }
            }

            if (type == "model")
            {
                totals.Models++;
                continue;
            }

            totals.Flats++;
            Assert.NotNull(document.Nodes[Assert.Single(node.Children)].Billboard);
        }

        Assert.Equal(native.Count, matched);
        Assert.Equal(roots.Count, placed);
        Assert.Equal(markers.Count, markersMatched);
        Assert.Equal(editorNodes.Count, editorMatched);
    }

    /// <summary>
    ///     A placed TEXTURE.199 flat of the oracle against the C# markers (B5): a record-10 flat outside a start slot has no
    ///     entry (counted as not created); any other has one entry of the oracle's record, the marker role FALL.EXE's
    ///     dispatch gives it, and a document position equal to the oracle's true translation, counted for each reading that
    ///     moves it (the readings change only a TEXTURE.199 placement's translation).
    /// </summary>
    /// <returns>True when an entry was matched.</returns>
    private static bool CompareMarker(JsonElement row, Dictionary<(int Slot, int Ordinal), JsonElement> markers,
        IReadOnlySet<int> startSlots, string[] readings, Totals totals, string where)
    {
        var slot = row.TryGetProperty("blockSlot", out var blockSlot) ? blockSlot.GetInt32() : -1;
        var ordinal = row.GetProperty("ordinal").GetInt32();
        if (IsNotCreated(row, startSlots))
        {
            Assert.False(markers.ContainsKey((slot, ordinal)), where + ": a record-10 flat outside the start slot has a marker");
            totals.NotCreated++;
            return false;
        }

        Assert.True(markers.TryGetValue((slot, ordinal), out var marker), where + ": no marker entry");
        Assert.Equal(row.GetProperty("record").GetInt32(), marker.GetProperty("record").GetInt32());
        var expectedRole = (row.GetProperty("record").GetInt32() & 0x1F) switch
        {
            10 => "Start",
            11 or 18 => "Quest",
            15 => "RandomMonster",
            16 => "FixedMonster",
            19 => "Treasure",
            20 => "RandomFlat",
            _ => "Plain"
        };
        Assert.Equal(expectedRole, marker.GetProperty("role").GetString());
        var matrices = row.GetProperty("matrix");
        var position = Numbers(marker.GetProperty("documentPosition"));
        Assert.False(Differs(position, Translation(Numbers(matrices.GetProperty("true")))),
            where + ": the marker's documentPosition is not the oracle's translation");
        for (var reading = 0; reading < readings.Length; reading++)
        {
            if (Differs(position, Translation(Numbers(matrices.GetProperty(readings[reading])))))
            {
                totals.Disagreements[reading]++;
            }
        }

        totals.Markers++;
        return true;
    }

    /// <summary>
    ///     A light's C# row against its oracle row: the radius, and the document position equal to the oracle's true 4x4
    ///     result and to the closed form worked out here from the oracle's position and cell; each wrong reading counted
    ///     where the oracle's position under it differs from the C# one.
    /// </summary>
    private static void CompareLight(JsonElement row, JsonElement actual, (int X, int Z) cell,
        string[] readings, Totals totals, string where)
    {
        totals.Lights++;
        Assert.Equal(row.GetProperty("radius").GetInt32(), actual.GetProperty("radius").GetInt32());
        var position = Integers(row.GetProperty("position"));
        double[] closed =
        [
            256.0 * (position[0] + 2048.0 * cell.X), -256.0 * position[1], 256.0 * (2048.0 - position[2] - 2048.0 * cell.Z)
        ];
        var documentPosition = Numbers(actual.GetProperty("documentPosition"));
        var oracle = row.GetProperty("documentPosition");
        Assert.False(Differs(documentPosition, closed), where + ": documentPosition is not the closed form");
        Assert.False(Differs(documentPosition, Numbers(oracle.GetProperty("true"))),
            where + ": documentPosition is not the oracle's");
        for (var reading = 0; reading < readings.Length; reading++)
        {
            if (Differs(documentPosition, Numbers(oracle.GetProperty(readings[reading]))))
            {
                totals.LightDisagreements[reading]++;
            }
        }
    }

    /// <summary>
    ///     Each flat sprite row of the document against the oracle's sprite table: the same records as the placed flats
    ///     that are no TEXTURE.199 marker (a marker is no billboard and has no sprite row since B12), the header fields
    ///     equal, and the quad FALL.EXE draws (factor (256 + ScaleX) &amp; 0xFFFF on both axes, the logical-shift half
    ///     width, the height, the RDB lift from the signed sum), equal to the oracle's and worked out here; no retail sprite
    ///     has a factor that wraps (0 of 336).
    /// </summary>
    private static void CompareSprites(ModelDocument document, JsonElement rows, JsonElement sprites, Totals totals,
        string label)
    {
        var placed = DrawnSprites(rows);
        var described = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in document.NativeStates.Where(static candidate =>
                     candidate.Kind == DaggerfallSceneFlats.SpriteKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var row = json.RootElement;
            var name = row.GetProperty("sprite").GetString()!;
            Assert.True(described.Add(name), label + ": " + name + " is described twice");
            var expected = sprites.GetProperty(name);
            foreach (var field in new[] { "archive", "record", "width", "height", "frames" })
            {
                Assert.Equal(expected.GetProperty(field).GetInt32(), row.GetProperty(field).GetInt32());
            }

            var descriptor = row.GetProperty("descriptor");
            var scaleX = expected.GetProperty("scaleX").GetInt32();
            var scaleY = expected.GetProperty("scaleY").GetInt32();
            Assert.Equal(scaleX, descriptor.GetProperty("scaleX").GetInt32());
            Assert.Equal(scaleY, descriptor.GetProperty("scaleY").GetInt32());
            Assert.Equal(expected.GetProperty("editor").GetBoolean(), row.GetProperty("editor").GetBoolean());
            // FALL.EXE (RE-26): factor = (256 + ScaleX) & 0xFFFF for both axes (ScaleY is never read); the drawn half width is
            // (w factor) >> 1 and the height h factor native units; the RDB lift is floor(trunc((256 + ScaleX) h / 256) / 2)
            // from the signed sum (C# integer division truncates toward zero and >> on an int is arithmetic, as the engine).
            var width = expected.GetProperty("width").GetInt32();
            var height = expected.GetProperty("height").GetInt32();
            var factor = (256 + scaleX) & 0xFFFF;
            var halfWidth = (long)width * factor >> 1;
            var quadHeight = (long)height * factor;
            var lift = (256 + scaleX) * height / 256 >> 1;
            var oracleQuad = expected.GetProperty("quad");
            Assert.Equal((factor, halfWidth, quadHeight, (long)lift),
                (oracleQuad.GetProperty("factor").GetInt32(), oracleQuad.GetProperty("halfWidth").GetInt64(),
                    oracleQuad.GetProperty("height").GetInt64(), oracleQuad.GetProperty("lift").GetInt64()));
            Assert.Equal(factor, row.GetProperty("factor").GetInt32());
            Assert.Equal(halfWidth, row.GetProperty("halfWidth").GetInt64());
            Assert.Equal(quadHeight, row.GetProperty("quadHeight").GetInt64());
            Assert.Equal(lift, row.GetProperty("lift").GetInt64());
            Assert.Equal(2.0 * halfWidth / 256.0, row.GetProperty("blockWidth").GetDouble(), 9);
            Assert.Equal(quadHeight / 256.0, row.GetProperty("blockHeight").GetDouble(), 9);
            Assert.Equal(scaleX != 0, row.GetProperty("scaleApplied").GetBoolean());
            totals.Sprites.Add(name);
            if (scaleX != 0)
            {
                totals.ScaledSprites.Add(name);
            }

            if (256 + scaleX <= 0)
            {
                totals.FallbackSprites.Add(name);
            }
        }

        Assert.True(placed.SetEquals(described), label + ": the sprite rows are not the placed flats' sprites");
    }

    /// <summary>The persons rows' entries (B5) by their FLATS.CFG gate, each one drawn.</summary>
    private static void CountPersons(ModelDocument document, Totals totals)
    {
        foreach (var state in document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.PersonsKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            foreach (var person in json.RootElement.GetProperty("persons").EnumerateArray())
            {
                Assert.True(person.GetProperty("drawn").GetBoolean(), person.GetRawText());
                var gate = person.GetProperty("flatsCfg").GetProperty("gate").GetString()!;
                totals.PersonGates[gate] = totals.PersonGates.GetValueOrDefault(gate) + 1;
            }
        }
    }

    /// <summary>The dungeon record row's slots against the oracle's cells: grid, number, family, start and block, all resolved.</summary>
    private static void CompareRecordRow(ModelDocument document, JsonElement dungeon, string label)
    {
        using var json = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.DungeonKind).PayloadJson);
        var slots = json.RootElement.GetProperty("slots").EnumerateArray().ToList();
        var cells = dungeon.GetProperty("blocks").EnumerateArray().ToList();
        Assert.Equal(cells.Count, slots.Count);
        Assert.Equal(cells.Count, json.RootElement.GetProperty("blockCount").GetInt32());
        for (var k = 0; k < cells.Count; k++)
        {
            var where = string.Create(CultureInfo.InvariantCulture, $"{label}: slot {k}");
            Assert.Equal(cells[k].GetProperty("slot").GetInt32(), slots[k].GetProperty("slot").GetInt32());
            foreach (var (oracleField, field) in new[] { ("x", "x"), ("z", "z"), ("number", "number"), ("index", "family") })
            {
                Assert.True(cells[k].GetProperty(oracleField).GetInt32() == slots[k].GetProperty(field).GetInt32(),
                    where + ": " + field);
            }

            Assert.Equal(cells[k].GetProperty("start").GetBoolean(), slots[k].GetProperty("start").GetBoolean());
            Assert.Equal(cells[k].GetProperty("block").GetString(), slots[k].GetProperty("block").GetString());
            Assert.True(slots[k].GetProperty("resolved").GetBoolean(), where + ": not resolved");
        }
    }

    /// <summary>The document's object rows (models, flats and lights of every placed block) by slot (-1 alone) and ordinal.</summary>
    private static Dictionary<(int Slot, int Ordinal), (string Type, JsonElement Row, JsonElement Grid)> NativeObjects(
        ModelDocument document)
    {
        var objects = new Dictionary<(int Slot, int Ordinal), (string Type, JsonElement Row, JsonElement Grid)>();
        foreach (var state in document.NativeStates)
        {
            var (type, array) = state.Kind switch
            {
                DaggerfallSceneNativeState.PlacementsKind => ("model", "models"),
                DaggerfallSceneNativeState.FlatsKind => ("flat", "flats"),
                DaggerfallSceneNativeState.LightsKind => ("light", "lights"),
                _ => (string.Empty, string.Empty)
            };
            if (type.Length == 0)
            {
                continue;
            }

            using var json = JsonDocument.Parse(state.PayloadJson);
            var root = json.RootElement.Clone();
            var slotValue = root.GetProperty("slot");
            var slot = slotValue.ValueKind == JsonValueKind.Null ? -1 : slotValue.GetInt32();
            var grid = root.GetProperty("grid");
            foreach (var row in root.GetProperty(array).EnumerateArray())
            {
                objects.Add((slot, row.GetProperty("ordinal").GetInt32()), (type, row, grid));
            }
        }

        return objects;
    }

    /// <summary>The placement identity the oracle row implies: <c>[block:&lt;slot&gt;/]object:k</c> or <c>flat:k</c>.</summary>
    private static string Identity(JsonElement row, string prefix)
    {
        var block = row.TryGetProperty("blockSlot", out var slot)
            ? "block:" + slot.GetInt32().ToString(CultureInfo.InvariantCulture) + "/"
            : string.Empty;
        return block + prefix + row.GetProperty("ordinal").GetInt32().ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A sprite's name as the oracle keys it, <c>TEXTURE.aaa#r</c>.</summary>
    private static string SpriteName(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{record}");
    }

    /// <summary>Per reading, the count the oracle states.</summary>
    private static int[] Counts(JsonElement counts, IReadOnlyList<string> readings)
    {
        return readings.Select(reading => counts.GetProperty(reading).GetInt32()).ToArray();
    }

    /// <summary>Whether two equal-length vectors differ by more than 1e-4 in any lane (the oracle's control threshold).</summary>
    private static bool Differs(IReadOnlyList<double> left, IReadOnlyList<double> right)
    {
        Assert.Equal(left.Count, right.Count);
        return left.Zip(right, static (a, b) => Math.Abs(a - b)).Max() > 0.0001;
    }

    /// <summary>Reads the oracle's or a row's numbers without applying production transform rules.</summary>
    private static double[] Numbers(JsonElement values)
    {
        return values.EnumerateArray().Select(static value => value.GetDouble()).ToArray();
    }

    /// <summary>Reads an integer array.</summary>
    private static int[] Integers(JsonElement values)
    {
        return values.EnumerateArray().Select(static value => value.GetInt32()).ToArray();
    }

    /// <summary>Reads an ARCH3D id that may be null (a slot holding no numbered id).</summary>
    private static uint? OptionalId(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Null ? null : value.GetUInt32();
    }

    /// <summary>The lowercase SHA-256 of some bytes.</summary>
    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Running totals of one comparison, counted from the C# rows the oracle rows matched.</summary>
    private sealed class Totals(int readings)
    {
        /// <summary>Objects (models, flats and lights) whose C# row matched.</summary>
        public int Objects { get; set; }

        /// <summary>Placed models.</summary>
        public int Models { get; set; }

        /// <summary>Placed flats.</summary>
        public int Flats { get; set; }

        /// <summary>Placed TEXTURE.199 flats matched to a marker entry.</summary>
        public int Markers { get; set; }

        /// <summary>Placed TEXTURE.199 record-10 flats outside a start slot (no marker, no node).</summary>
        public int NotCreated { get; set; }

        /// <summary>Light rows.</summary>
        public int Lights { get; set; }

        /// <summary>Object rows (any kind) in lists FALL.EXE never loads.</summary>
        public int Unloaded { get; set; }

        /// <summary>Model rows FALL.EXE deletes off a dungeon's grid origin.</summary>
        public int Deleted { get; set; }

        /// <summary>
        ///     Models FALL.EXE does not keep (never loaded, or deleted) matched to their editor-layer placement (owner ruling
        ///     2026-10-14).
        /// </summary>
        public int Editor { get; set; }

        /// <summary>Per wrong reading, the placements whose matrix it changes.</summary>
        public int[] Disagreements { get; } = new int[readings];

        /// <summary>Per wrong reading, the lights whose document position it changes.</summary>
        public int[] LightDisagreements { get; } = new int[readings];

        /// <summary>Distinct flat sprites described.</summary>
        public HashSet<string> Sprites { get; } = new(StringComparer.Ordinal);

        /// <summary>Distinct flat sprites with a non-zero scale.</summary>
        public HashSet<string> ScaledSprites { get; } = new(StringComparer.Ordinal);

        /// <summary>Distinct flat sprites whose 256 + ScaleX is not positive (FALL.EXE's 16-bit factor wraps).</summary>
        public HashSet<string> FallbackSprites { get; } = new(StringComparer.Ordinal);

        /// <summary>The persons rows' entries by FLATS.CFG gate (B5).</summary>
        public Dictionary<string, int> PersonGates { get; } = new(StringComparer.Ordinal);
    }
}
