using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard.RedguardSceneRetailSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     Retail migration of S2 source preparation against the independent October 5 raw-field collection.
///     These tests do not compose, decode meshes/textures, render, or turn native-only records into typed scene content.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSceneSourceRetailTests
{
    /// <summary>Checks all pinned maps, original native spans, request order and separately measured numeric/resource maxima.</summary>
    [Fact]
    public async Task AllSourceMapsKeepPinnedSpansCountsAndNumericDomains()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        var statics = 0;
        var objects = 0;
        var flats = 0;
        var outOfMaskComponents = 0;
        var maxSource = 0;
        var maxChunks = 0;
        var maxRawObjects = 0;
        var maxStatics = 0;
        var maxFlats = 0;
        var maxRequests = 0;
        var maxPlacements = 0;
        var translationError = 0d;
        var staticError = 0d;
        foreach (var expected in cover.RootElement.GetProperty("maps").EnumerateArray())
        {
            var source = await SourceAsync(root, expected, token);
            Assert.Equal(expected.GetProperty("rawObjects").GetInt32(), source.Objects.Count);
            Assert.Equal(expected.GetProperty("statics").GetInt32(), source.Statics.Count);
            Assert.Equal(expected.GetProperty("flats").GetInt32(), source.Flats.Count);
            var eligible = source.Objects.Count(static row => row.HasMesh && row.MeshStem.Length != 0);
            Assert.Equal(expected.GetProperty("eligibleObjects").GetInt32(), eligible);
            Assert.Equal(expected.GetProperty("placementsWithoutTerrain").GetInt32(), source.PlacementCount);
            Assert.Equal(expected.GetProperty("meshRequests").EnumerateArray().Select(static value => value.GetString()), source.MeshNames);
            var chunks = expected.GetProperty("chunks").EnumerateArray().ToArray();
            Assert.Equal(chunks.Length, source.Chunks.Count);
            for (var index = 0; index < chunks.Length; index++)
            {
                var chunk = source.Chunks[index];
                Assert.Equal(chunks[index].GetProperty("tag").GetString(), chunk.Tag);
                Assert.Equal(chunks[index].GetProperty("offset").GetInt32(), chunk.Offset);
                Assert.Equal(chunks[index].GetProperty("length").GetInt32(), chunk.Length);
                Assert.Equal(chunks[index].GetProperty("sha256").GetString(), Hash(source.Bytes.Span.Slice(chunk.Offset, chunk.Length)));
            }
            var masked = 0;
            foreach (var row in source.Objects)
            {
                masked += new[] { row.Rotation.X, row.Rotation.Y, row.Rotation.Z }.Count(static value => value is < 0 or >= 2048);
                var position = RedguardSceneUnits.Object(row).Translation;
                translationError = Math.Max(translationError, ObjectTranslationError(position, row.Position));
            }
            foreach (var row in source.Statics)
            {
                var transform = RedguardSceneUnits.Static(row);
                translationError = Math.Max(translationError, TranslationError(transform.Translation, row.Position, 256));
                var columns = Columns(transform);
                for (var y = 0; y < 3; y++)
                for (var x = 0; x < 3; x++)
                {
                    // Q M Q with Q = diag(1, -1, -1): an entry changes sign when exactly one of its row and column is
                    // 1 or 2, that is when exactly one of them is 0.
                    var raw = row.Rotation[y * 3 + x] / 268435456d;
                    if ((x == 0) != (y == 0)) raw = -raw;
                    staticError = Math.Max(staticError, Math.Abs(columns[y * 4 + x] - raw));
                }
            }
            foreach (var row in source.Flats)
                translationError = Math.Max(translationError, TranslationError(RedguardSceneUnits.WorldPosition(row.Position), row.Position, 256));
            Assert.Equal(expected.GetProperty("outOfMaskAngleComponents").GetInt32(), masked);
            outOfMaskComponents += masked;
            statics += source.Statics.Count;
            objects += eligible;
            flats += source.Flats.Count;
            maxSource = Math.Max(maxSource, source.Bytes.Length);
            maxChunks = Math.Max(maxChunks, source.Chunks.Count);
            maxRawObjects = Math.Max(maxRawObjects, source.Objects.Count);
            maxStatics = Math.Max(maxStatics, source.Statics.Count);
            maxFlats = Math.Max(maxFlats, source.Flats.Count);
            maxRequests = Math.Max(maxRequests, source.MeshNames.Count);
            maxPlacements = Math.Max(maxPlacements, source.PlacementCount + (expected.GetProperty("terrainPresent").GetBoolean() ? 1 : 0));
        }
        Assert.Equal((4161, 1552, 956, 902), (statics, objects, flats, outOfMaskComponents));
        Assert.Equal((798907, 23, 972, 1691, 576, 468, 2778),
            (maxSource, maxChunks, maxRawObjects, maxStatics, maxFlats, maxRequests, maxPlacements));
        Assert.Equal(0, translationError);
        Assert.Equal(2.98023223876953125e-8, staticError);
        Assert.Equal(1d / 20480, RedguardSceneUnits.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, RedguardSceneUnits.Units.Provenance);
        Assert.True(maxSource < RedguardSceneSource.MaximumSourceBytes);
        Assert.True(maxPlacements < RedguardSceneSource.MaximumPlacements);
        // These selected-read maxima are independently measured evidence, not a full operation-memory estimate.
        var measured = cover.RootElement.GetProperty("maxima");
        Assert.True(measured.GetProperty("selectedBytesPerMap").GetInt64() < RedguardSceneRob.MaximumSelectedBytes);
        Assert.True(measured.GetProperty("selectedMeshBytes").GetInt32() < RedguardSceneRob.MaximumMeshBytes);
        Assert.True(measured.GetProperty("directoryCount").GetInt32() < RedguardSceneRob.MaximumSegments);
    }

    /// <summary>Compares 25 feature/value samples, including nonmesh native rows, exact flat identities and dense 4.28 matrices.</summary>
    [Fact]
    public async Task SampledSourceFieldsAndPlacementsMatchTheIndependentCover()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        foreach (var group in cover.RootElement.GetProperty("samples").EnumerateArray().GroupBy(static row => row.GetProperty("map").GetString()!))
        {
            var source = await SourceAsync(root, Map(cover.RootElement, group.Key), token);
            foreach (var sample in group)
            {
                var expected = sample.GetProperty("row");
                var index = expected.GetProperty("index").GetInt32();
                switch (sample.GetProperty("kind").GetString())
                {
                    case "objects":
                        var placement = source.Objects[index];
                        ObjectFields(expected, placement);
                        Matrix(expected.GetProperty("documentMatrixColumn"), RedguardSceneUnits.Object(placement), 2e-6);
                        break;
                    case "statics":
                        var mesh = source.Statics[index];
                        Assert.Equal(index, mesh.Index);
                        Assert.Equal(expected.GetProperty("meshName").GetString(), mesh.MeshName);
                        Assert.Equal(Integers(expected.GetProperty("matrixWordsRaw")), mesh.Rotation);
                        Assert.Equal(Integers(expected.GetProperty("positionWorld")), new[] { mesh.Position.X, mesh.Position.Y, mesh.Position.Z });
                        Matrix(expected.GetProperty("documentMatrixColumn"), RedguardSceneUnits.Static(mesh), 2.98023223876953125e-8);
                        break;
                    case "flats":
                        var flat = source.Flats[index];
                        Assert.Equal(index, flat.Index);
                        Assert.Equal(Integers(expected.GetProperty("positionWorld")), new[] { flat.Position.X, flat.Position.Y, flat.Position.Z });
                        Assert.Equal(expected.GetProperty("textureArchive").GetInt32(), flat.TextureArchive);
                        Assert.Equal(expected.GetProperty("textureRecord").GetInt32(), flat.TextureRecord);
                        var rawWord = BinaryPrimitives.ReadUInt16LittleEndian(source.Bytes.Span[(expected.GetProperty("recordOffset").GetInt32() + 20)..]);
                        Assert.Equal(expected.GetProperty("textureWordRaw").GetInt32(), rawWord);
                        var position = RedguardSceneUnits.WorldPosition(flat.Position);
                        Assert.Equal(Integers(expected.GetProperty("documentTranslation")).Select(static value => (float)value),
                            new[] { position.X, position.Y, position.Z });
                        break;
                    default: Assert.Fail("Unrecognized independent cover kind."); break;
                }
            }
        }
    }

    /// <summary>Same-count raw mutations must change the typed value while the original owned source stays unchanged.</summary>
    [Fact]
    public async Task SameCountFieldMutationsRejectPlausibleWrongReadings()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        var source = await SourceAsync(root, Map(cover.RootElement, "ISLAND"), token);
        var originalHash = source.Sha256;
        var samples = cover.RootElement.GetProperty("samples").EnumerateArray().Where(static item => item.GetProperty("map").GetString() == "ISLAND").ToArray();
        var flat = Assert.Single(samples, static item => item.GetProperty("kind").GetString() == "flats" && item.GetProperty("row").GetProperty("index").GetInt32() == 0).GetProperty("row");
        var swappedTexture = source.Bytes.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(swappedTexture.AsSpan(flat.GetProperty("recordOffset").GetInt32() + 20), 44800);
        using var flatStream = new MemoryStream(swappedTexture, false);
        var changedFlat = RedguardSceneSource.Read(flatStream, "ISLAND.RGM", token);
        Assert.Equal(source.Flats.Count, changedFlat.Flats.Count);
        Assert.Equal((350, 0), (changedFlat.Flats[0].TextureArchive, changedFlat.Flats[0].TextureRecord));
        Assert.Equal((350, 2), (source.Flats[0].TextureArchive, source.Flats[0].TextureRecord));
        Assert.NotEqual(originalHash, changedFlat.Sha256);
        var placement = Assert.Single(samples, static item => item.GetProperty("kind").GetString() == "objects" && item.GetProperty("row").GetProperty("index").GetInt32() == 59).GetProperty("row");
        var swappedAngles = source.Bytes.ToArray();
        var start = placement.GetProperty("recordOffset").GetInt32();
        BinaryPrimitives.WriteInt32LittleEndian(swappedAngles.AsSpan(start + 42), -512);
        BinaryPrimitives.WriteInt32LittleEndian(swappedAngles.AsSpan(start + 46), -128);
        using var objectStream = new MemoryStream(swappedAngles, false);
        var changedObject = RedguardSceneSource.Read(objectStream, "ISLAND.RGM", token);
        Assert.Equal(source.Objects.Count, changedObject.Objects.Count);
        Assert.Equal((-128, -512), (source.Objects[59].Rotation.Y, source.Objects[59].Rotation.Z));
        Assert.Equal((-512, -128), (changedObject.Objects[59].Rotation.Y, changedObject.Objects[59].Rotation.Z));
        var wanted = Numbers(placement.GetProperty("documentMatrixColumn"));
        var changed = Columns(RedguardSceneUnits.Object(changedObject.Objects[59]));
        Assert.True(wanted.Zip(changed, static (left, right) => Math.Abs(left - right)).Max() > 0.1);
        // Native positions must not be divided by 256 here; meters remain a writer-stage assumption.
        var actualTranslation = RedguardSceneUnits.Object(source.Objects[490]).Translation;
        Assert.Equal("TS_WAGON", source.Objects[490].ObjectName);
        Assert.Equal("BWAGA001.", source.Objects[490].MeshName);
        Assert.Equal("BWAGA001", source.Objects[490].MeshStem);
        Assert.Equal(-1, source.Objects[490].MeshSlot);
        // Stored (12365824, -331520, 10846208), each a multiple of 256, so 256 (pos >> 8) is the stored value; under Q it is
        // (12365824, 331520, -10846208). Divided by 256 (world units) it would be (48304, 1295, -42368); the staged
        // version-1 frame diag(1, -1, 1) gave (12365824, 331520, 10846208).
        Assert.Equal(new Vector3(12365824, 331520, -10846208), actualTranslation);
        Assert.NotEqual(new Vector3(48304, 1295, -42368), actualTranslation);
        Assert.NotEqual(new Vector3(12365824, 331520, 10846208), actualTranslation);
        Assert.Equal(originalHash, Hash(source.Bytes.Span));
    }

    /// <summary>Companion names preserve first world registration, declared/fallback order, optionality and cancellation.</summary>
    [Fact]
    public async Task RetailCompanionPlansRetainRegistryAndOrderedCandidates()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        var registry = await WholeAsync(root, WholePin(cover.RootElement, "WORLD.INI"), RedguardSceneCompanionPlan.MaximumRegistryBytes, token);
        Assert.Equal(18913, registry.Length);
        var palettes = cover.RootElement.GetProperty("wholeFiles").EnumerateArray()
            .Where(static row => row.GetProperty("path").GetString()!.EndsWith(".COL", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.Equal(8, palettes.Length);
        foreach (var palette in palettes)
        {
            // Presence and original bytes are independent from the ordered candidate names; no palette is decoded here.
            var bytes = await WholeAsync(root, palette, 776, token);
            Assert.Equal(776, bytes.Length);
        }
        foreach (var map in cover.RootElement.GetProperty("maps").EnumerateArray())
        {
            var expected = map.GetProperty("companions");
            using var borrowed = new MemoryStream(registry, false);
            var plan = RedguardSceneCompanionPlan.Read(borrowed, map.GetProperty("stem").GetString()! + ".RGM", token);
            Assert.Equal(registry, plan.RegistryBytes.ToArray());
            Assert.True(borrowed.CanRead);
            Assert.Equal(Path.GetFileName(expected.GetProperty("archive").GetString()), plan.ArchiveName);
            var world = expected.GetProperty("selectedWorldIndex");
            int? expectedWorld = world.ValueKind == JsonValueKind.Null ? null : world.GetInt32();
            Assert.Equal(expectedWorld, plan.WorldIndex);
            Assert.Equal(expected.GetProperty("paletteCandidates").EnumerateArray().Select(static value => Path.GetFileName(value.GetString()!)), plan.PaletteCandidates);
            Assert.Equal(Path.GetFileName(expected.GetProperty("terrain").GetString()), plan.TerrainCandidate);
            Assert.Equal(expected.GetProperty("terrainOptional").GetBoolean(), plan.TerrainIsOptional);
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var source = new MemoryStream(registry, false);
        Assert.Throws<OperationCanceledException>(() => RedguardSceneCompanionPlan.Read(source, "ISLAND.RGM", canceled.Token));
        Assert.Equal(0, source.Position);
        Assert.True(source.CanRead);
        Assert.Equal(6, cover.RootElement.GetProperty("maps").EnumerateArray().Count(static row => row.GetProperty("terrainPresent").GetBoolean()));
    }

    /// <summary>Three selected prior pins remain archive-local; the sole empty segment names original seven-frame data only.</summary>
    [Fact]
    public async Task SelectedPriorPayloadPinsAndPlaceholderRemainExactAndBorrowed()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        var checkedPins = 0;
        foreach (var archive in cover.RootElement.GetProperty("selectedArchives").EnumerateArray())
        {
            var relative = archive.GetProperty("path").GetString()!;
            var pins = cover.RootElement.GetProperty("selectedPins").EnumerateArray().Where(row => row.GetProperty("archive").GetString() == relative).ToArray();
            var requests = pins.Select(static row => row.GetProperty("name").GetString()!).ToArray();
            await using var borrowed = new FileStream(RequirePath(root, relative), FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous | FileOptions.RandomAccess);
            borrowed.Position = 7;
            await RequireDirectoryAsync(borrowed, archive, token);
            Assert.Equal(7, borrowed.Position);
            var first = archive.GetProperty("unselectedFirst");
            Assert.DoesNotContain(first.GetProperty("name").GetString()!, requests);
            using var guard = new RedguardRetailBorrowedStream(borrowed, first.GetProperty("offset").GetInt64(), first.GetProperty("length").GetInt64());
            var selected = RedguardSceneRob.ReadSelected(guard, requests, token);
            Assert.Equal(7, borrowed.Position);
            Assert.False(guard.WasDisposed);
            Assert.Equal(requests.Length, selected.Count);
            foreach (var pin in pins)
            {
                var actual = selected[pin.GetProperty("name").GetString()!];
                Assert.Equal(pin.GetProperty("headerOffset").GetInt64(), actual.HeaderOffset);
                Assert.Equal(pin.GetProperty("offset").GetInt64(), actual.HeaderOffset + 80);
                Assert.Equal(pin.GetProperty("headerHex").GetString(), Convert.ToHexStringLower(actual.Header.Span));
                Assert.Equal(pin.GetProperty("length").GetInt32(), actual.Payload.Length);
                Assert.Equal(pin.GetProperty("sha256").GetString(), Hash(actual.Payload.Span));
                Assert.Equal(pin.GetProperty("placeholder").GetBoolean(), actual.PlaceholderName is not null);
                if (actual.PlaceholderName is not null)
                {
                    Assert.Equal(367, pin.GetProperty("index").GetInt32());
                    Assert.Equal(512u, BinaryPrimitives.ReadUInt32LittleEndian(actual.Header.Span[12..]));
                    Assert.Equal("BWAGA001.3DC", actual.PlaceholderName);
                    var loose = await WholeAsync(root, WholePin(cover.RootElement, "3dart/BWAGA001.3DC"), 40988, token);
                    Assert.Equal(40988, loose.Length);
                    Assert.Equal(pin.GetProperty("meshHeader").GetProperty("headerHex").GetString(), Convert.ToHexStringLower(loose.AsSpan(0, 64)));
                    Assert.Equal(7, BinaryPrimitives.ReadInt32LittleEndian(loose.AsSpan(16)));
                    Assert.Equal(152, BinaryPrimitives.ReadInt32LittleEndian(loose.AsSpan(4)));
                    Assert.Equal(204, BinaryPrimitives.ReadInt32LittleEndian(loose.AsSpan(8)));
                    // This is original source identity, not a decoded keyframe, pose, UV interpretation or renderer result.
                }
                checkedPins++;
            }
            using var cancel = new CancellationTokenSource();
            using var canceling = new RedguardRetailBorrowedStream(borrowed, first.GetProperty("offset").GetInt64(), first.GetProperty("length").GetInt64(), cancel);
            Assert.Throws<OperationCanceledException>(() => RedguardSceneRob.ReadSelected(canceling, requests, cancel.Token));
            Assert.Equal(7, borrowed.Position);
            Assert.False(canceling.WasDisposed);
            Assert.True(borrowed.CanRead);
        }
        Assert.Equal(3, checkedPins);
        var unselected = Assert.Single(cover.RootElement.GetProperty("priorPayloadPinCoverage").EnumerateArray(), static value => value.GetProperty("name").GetString() == "GR_COMP");
        Assert.Equal("not-selected; payload-hash-unverified", unselected.GetProperty("verification").GetString());
    }

    /// <summary>All four stored WLD sources retain complete bytes and independently collected layer identities without triangulation.</summary>
    [Fact]
    public async Task StoredTerrainSourceRetainsWholePinsHeadersAndLayerOrder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RequireRoot();
        var token = TestContext.Current.CancellationToken;
        using var cover = await CoverAsync(token);
        Assert.Equal(4, cover.RootElement.GetProperty("terrains").GetArrayLength());
        foreach (var expected in cover.RootElement.GetProperty("terrains").EnumerateArray())
        {
            var bytes = await WholeAsync(root, expected, RedguardWldFile.FileLength, token);
            using var borrowed = new MemoryStream(bytes, false);
            var source = RedguardSceneTerrainSource.Read(borrowed, Path.GetFileName(expected.GetProperty("path").GetString())!, token);
            Assert.True(borrowed.CanRead);
            Assert.Equal(bytes, source.Bytes.ToArray());
            Assert.Equal(expected.GetProperty("sha256").GetString(), source.Sha256);
            Assert.Equal(expected.GetProperty("header").EnumerateArray().Select(static value => value.GetUInt32()), source.World.Header);
            Assert.Equal(new[] { 1184, 66742, 132300, 197858 }, source.World.Tiles.Select(static tile => tile.Offset));
            Assert.All(source.World.Tiles, static tile => Assert.Equal(302, tile.TextureSet));
            for (var index = 0; index < source.World.Tiles.Count; index++)
                Assert.Equal(expected.GetProperty("tiles")[index].GetProperty("headerHex").GetString(),
                    Convert.ToHexStringLower(source.World.Tiles[index].RawHeader));
            var layers = new[] { source.World.HeightLayer, source.World.ScatterLayer, source.World.SurfaceLayer, source.World.UnusedLayer };
            for (var index = 0; index < layers.Length; index++)
                Assert.Equal(expected.GetProperty("layerSha256")[index].GetString(), Hash(layers[index].Indices));
            Assert.All(source.World.ScatterLayer.Indices, static value => Assert.Equal(0, value));
            Assert.All(source.World.UnusedLayer.Indices, static value => Assert.Equal(0, value));
        }
    }

    /// <summary>
    ///     Measures only Float32 translation conversion against the retained signed source integer domain, under the scene
    ///     frame Q = diag(1, -1, -1) (x kept, y and z negated).
    /// </summary>
    private static double TranslationError(Vector3 actual, RedguardRgmVector source, int multiplier) =>
        Math.Max(Math.Abs(actual.X - source.X * (double)multiplier),
            Math.Max(Math.Abs(actual.Y + source.Y * (double)multiplier), Math.Abs(actual.Z + source.Z * (double)multiplier)));

    /// <summary>
    ///     An MPOB translation's Float32 error against where RG.EXE draws it, 256 (pos &gt;&gt; 8) per component (an arithmetic
    ///     shift, sar 8 at 0x91F2E..0x91F5F), under Q.
    /// </summary>
    private static double ObjectTranslationError(Vector3 actual, RedguardRgmVector source) =>
        Math.Max(Math.Abs(actual.X - 256d * (source.X >> 8)),
            Math.Max(Math.Abs(actual.Y + 256d * (source.Y >> 8)), Math.Abs(actual.Z + 256d * (source.Z >> 8))));
}
