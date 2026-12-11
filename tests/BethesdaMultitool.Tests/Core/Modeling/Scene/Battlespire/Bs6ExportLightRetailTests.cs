using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) of the Battlespire export light (LIT-EXPORT stage 1) on the retail install: L1
///     read as a <c>--light game</c> conversion through the registered reader, against the world view's lit read of the
///     same level (the variants the B10 centroid check validated: <c>centroidCheck</c>, L1 14,641 plane placements, 0
///     differ, docs/formats/reference/battlespire.md) and against the committed L1 figures; and L4_OLD, which no LEVELS.TXT
///     line names.
/// </summary>
/// <remarks>
///     <para>
///         Committed figures (docs/formats/battlespire-bsi-lighting-20261008.md, "Retail L1", line 220, and
///         <c>BattlespireLightingRetailTests</c>, measured by an independent Python walk): A 1,024 from LEVELS.TXT line 1;
///         458 placements; 14,760 drawn planes, row 2 keeping 5,240 and row 31 holding 2,451; 14,641 lit planes; the 6
///         drawn flats at rows 28 (1) and 30 (5); 1,469 variants in the world view's read. L4_OLD: "a level with no
///         LEVELS.TXT line (L4_OLD) stays unlit" (battlespire.md).
///     </para>
///     <para>
///         The export must draw every primitive at the world view's row (the same material name, row suffix included, at
///         every mesh and primitive of the two composed documents) and through the same pixels: an unkeyed variant is the
///         world view's PNG byte for byte, a keyed one (Mask) the same indices and colours with alpha 0 at index 0 only.
///         Every variant material samples Nearest. The counts the export's light row states are printed (they are not
///         committed figures).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Bs6ExportLightRetailTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     L1's export draws the world view's row on every primitive, keys texel 0 where it keys it (at least the drawn
    ///     flats), samples Nearest, keeps the committed census, and states its light row first (Degraded: L1's lights
    ///     register on 7,660 faces, which have no proved bound). Near misses: an export lit by another line (every row
    ///     differs from the world view's), an export that keeps texel 0 opaque on the flats (no Mask material), or one that
    ///     keeps the read sampler.
    /// </summary>
    [Fact]
    public async Task L1_ExportDrawsTheWorldViewsRows_KeyedAndNearest()
    {
        var gameData = GameData();
        ModelDocument world;
        await using (var source = BattlespireWorldSource.Open(gameData))
        {
            await source.LoadCatalogAsync(Token);
            world = Assert.IsType<ModelDocument>(await source.Content.LoadModelAsync("battlespire/level/L1", Token));
        }

        var export = await ReadExportAsync(gameData, "L1.BS6");

        var row = export.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        var text = row.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("Battlespire L1, LEVELS.TXT line 1 (", text, StringComparison.Ordinal);
        Assert.Contains("A 1024, not under water", text, StringComparison.Ordinal);
        Assert.Contains("Outcome Degraded", text, StringComparison.Ordinal);

        using var lighting = Lighting(export);
        var root = lighting.RootElement;
        Assert.Equal((1024, 1, 458), (root.GetProperty("a").GetInt32(), root.GetProperty("line").GetInt32(),
            root.GetProperty("placements").GetInt32()));
        var planes = root.GetProperty("planesByRow");
        Assert.Equal(14_760, planes.EnumerateObject().Sum(static property => property.Value.GetInt32()));
        Assert.Equal((5_240, 2_451), (planes.GetProperty("2").GetInt32(), planes.GetProperty("31").GetInt32()));
        Assert.Equal(14_641, root.GetProperty("litPlanes").GetInt32());
        var flats = root.GetProperty("flatsByRow");
        Assert.Equal((1, 5), (flats.GetProperty("28").GetInt32(), flats.GetProperty("30").GetInt32()));
        var exportCounts = root.GetProperty("export");
        var exact = exportCounts.GetProperty("exactTriangles").GetInt32();
        var unsupported = exportCounts.GetProperty("unsupportedTriangles").GetInt32();
        Assert.True(unsupported > 0, "L1's lights register on 7,660 faces");
        Assert.True(exact > 0, "L1 has 7,092 faces that register no light");
        using var worldLighting = Lighting(world);
        Assert.Equal(1_469, worldLighting.RootElement.GetProperty("variants").GetProperty("distinct").GetInt32());

        Assert.Equal(world.Meshes.Count, export.Meshes.Count);
        var compared = 0;
        var keyed = 0;
        for (var m = 0; m < world.Meshes.Count; m++)
        {
            var worldPrimitives = world.Meshes[m].Primitives;
            var exportPrimitives = export.Meshes[m].Primitives;
            Assert.Equal(worldPrimitives.Count, exportPrimitives.Count);
            for (var p = 0; p < worldPrimitives.Count; p++)
            {
                Assert.Equal(worldPrimitives[p].Indices, exportPrimitives[p].Indices);
                if (worldPrimitives[p].MaterialIndex is not { } worldIndex ||
                    exportPrimitives[p].MaterialIndex is not { } exportIndex)
                {
                    Assert.Equal(worldPrimitives[p].MaterialIndex, exportPrimitives[p].MaterialIndex);
                    continue;
                }

                var worldMaterial = world.Materials[worldIndex];
                var exportMaterial = export.Materials[exportIndex];
                Assert.Equal(worldMaterial.Name, exportMaterial.Name);
                if (!worldMaterial.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal))
                {
                    continue;
                }

                compared++;
                var exportTexture = Assert.NotNull(exportMaterial.Texture);
                var sampler = export.Samplers[exportTexture.SamplerIndex];
                Assert.Equal((SceneTextureFilter.Nearest, SceneTextureFilter.Nearest),
                    (sampler.MinFilter, sampler.MagFilter));
                var worldPng = Png(world.Images[Assert.NotNull(worldMaterial.Texture).ImageIndex]);
                var exportPng = Png(export.Images[exportTexture.ImageIndex]);
                if (exportMaterial.AlphaMode == SceneAlphaMode.Mask)
                {
                    keyed++;
                    var drawn = ScenePaletteIndexImage.Decode(worldPng);
                    var baked = ScenePaletteIndexImage.Decode(exportPng);
                    Assert.Equal(drawn.Indices.ToArray(), baked.Indices.ToArray());
                    Assert.Equal(drawn.Palette.Select(static entry => entry with { A = 0 }),
                        baked.Palette.Select(static entry => entry with { A = 0 }));
                    Assert.Equal(0, baked.Palette[0].A);
                    Assert.All(baked.Palette.Skip(1), static entry => Assert.Equal(255, entry.A));
                }
                else
                {
                    Assert.Equal(worldPng, exportPng);
                }
            }
        }

        Assert.True(compared > 0, "L1's export draws lit variants");
        Assert.True(keyed > 0, "L1's 6 drawn flats key texel 0");
        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture,
            $"L1 export: {compared} lit primitives compared, {keyed} keyed; triangles {exact} exact, {unsupported} " +
            $"without a proved bound; {root.GetProperty("variants").GetProperty("distinct").GetInt32()} variants " +
            $"(the world view's 1,469)"));
    }

    /// <summary>
    ///     L4_OLD, which no LEVELS.TXT line names, exports unlit with the not-applied row first and its reason exactly
    ///     "no LEVELS.TXT line names this level" (the table reads, it names no such level). Near miss: a reader that lights
    ///     a level by another line, or by the first one.
    /// </summary>
    [Fact]
    public async Task L4Old_ExportsUnlit_NamingTheMissingLine()
    {
        var gameData = GameData();

        var export = await ReadExportAsync(gameData, "L4_OLD.BS6");

        var row = export.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, row.Code);
        Assert.Equal("The game's light is not applied: " + ClassicExportLight.NoLevelsLineReason + ".",
            row.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)));
        Assert.DoesNotContain(export.Materials, static material => material.Unlit);
        Assert.DoesNotContain(export.NativeStates, static state => state.Kind == Bs6SceneNativeState.LightingKind);
    }

    /// <summary>
    ///     Counts the original L1 game-light Blender package through production preparation without creating a ZIP or
    ///     starting Blender. This exceeds the old logical-member domain and must fit the unchanged physical carrier
    ///     limits after lossless transport packing; successful measurement does not qualify a saved .blend file.
    /// </summary>
    [Fact]
    public async Task L1_GameLight_BlenderPackageMeasurementFitsUnchangedCarrierLimits()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.SampleDirectory(
            @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)\GAMEDATA");
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire 2026-8-31 original build"));
        var archivePath = Path.Combine(gameData, "BS6.BSA");
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("BS6.BSA"));
        const string archiveSha256 = "CBC3D1513E536AB9B4235B84F12FEFF6A6E9EC6637805F1CCBCD79C9E6BD9D77";
        await using (var archiveInput = File.OpenRead(archivePath))
        {
            Assert.Equal(archiveSha256, Convert.ToHexString(await SHA256.HashDataAsync(archiveInput, Token)));
        }

        await using var source = new SceneArchiveSource(archivePath);
        AssetEntry? entry = null;
        await foreach (var candidate in source.EnumerateAsync(cancellationToken: Token))
        {
            if (!string.Equals(candidate.Reference.Path, "L1.BS6", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Assert.Null(entry);
            entry = candidate;
        }

        Assert.NotNull(entry);
        var item = new ModelSourceItem(source, entry);
        await using var input = await item.OpenReadAsync(Token);
        await using var companions = ClassicModelCompanions.OpenDataRoots([gameData], Bs6SceneMemory.MeshCompanionAllowance);
        await using var cache = BethesdaModelRegistration.CreateCache();
        var readOptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClassicExportLight.AppOption] = ClassicExportLight.GameValue
        };
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, readOptions,
            companions.ResolveAsync, ModelReadPurpose.Conversion);
        var document = new Bs6SceneModelReader().Read(item, context, Token).Document;
        using var lighting = Lighting(document);
        Assert.Equal(1024, lighting.RootElement.GetProperty("a").GetInt32());
        Assert.Equal(1, lighting.RootElement.GetProperty("line").GetInt32());
        Assert.Equal(ClassicExportLight.BakedCode, document.Diagnostics[0].Code);
        var lightText = document.Diagnostics[0].Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("A 1024, not under water", lightText, StringComparison.Ordinal);
        Assert.Contains("Outcome Degraded", lightText, StringComparison.Ordinal);

        var writer = new ModelBlendWriter(new ExternalToolSettings(
            Path.Combine(Path.GetTempPath(), "bmt-bs6-package-measurement-unused.json")));
        var environment = ModelBlendWriter.PreflightPackage(new Dictionary<string, string>(StringComparer.Ordinal), Token);
        var plan = writer.Plan(document, environment, new ModelConvertOptions(writer.Format), Token);
        const int jsonCap = 4 * 1024 * 1024;
        const int memberCap = 16384;
        const int chunkCap = 16384;
        const long totalCap = 128L * 1024 * 1024;
        TestContext.Current.SendDiagnosticMessage(JsonSerializer.Serialize(new
        {
            schema = "bmt.bs6-package-measurement/1", source = archivePath, archiveSha256,
            sourceIdentity = document.SourceIdentity,
            entry = "L1.BS6", light = "game", a = 1024, underWater = false, layers = "default",
            meshes = document.Meshes.Count, primitives = document.Meshes.Sum(static mesh => mesh.Primitives.Count),
            images = document.Images.Count, fidelityRows = plan.Fidelity.Rows.Count,
            caps = new { jsonBytes = jsonCap, physicalMembers = memberCap, persistentChunks = chunkCap, totalBytes = totalCap }
        }));
        var measured = await ModelBlendWriter.MeasurePackageAsync(plan, Token);
        TestContext.Current.SendDiagnosticMessage(JsonSerializer.Serialize(measured));

        Assert.True(measured.LogicalStreamCount > memberCap, "The original L1 must exercise the former member-count refusal.");
        Assert.InRange(measured.ManifestBytes, 1L, jsonCap);
        Assert.InRange(measured.RangeTableBytes, 1L, jsonCap);
        Assert.NotEmpty(measured.MetadataPageBytes);
        Assert.All(measured.MetadataPageBytes, static bytes => Assert.InRange(bytes, 1L, jsonCap));
        Assert.InRange(measured.PhysicalMemberCount, 1, memberCap);
        Assert.InRange(measured.PersistentChunkCount, 1L, chunkCap);
        Assert.InRange(measured.SourceCarrierIndexBoundBytes, 1L, jsonCap);
        Assert.InRange(measured.TotalOriginalBytes, 1L, totalCap);
        Assert.True(measured.SourceSnapshotBytes > 0 && measured.PackedStreamBytes > 0 && measured.ImageBytes > 0,
            "Count the original source, actual geometry streams, and original image payloads.");
    }

    private static string GameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        return gameData;
    }

    /// <summary>
    ///     A level read as an export conversion through the registered reader: its bytes from BS6.BSA, or loose in GAMEDATA
    ///     (exactly one of the two must hold it), the classic companions over GAMEDATA (which answer LEVELS.TXT there), and
    ///     the option <c>bmt.light = game</c>.
    /// </summary>
    private static async Task<ModelDocument> ReadExportAsync(string gameData, string name)
    {
        byte[]? archived = null;
        using (var archive = ArchiveReader.Open(Path.Combine(gameData, "BS6.BSA")))
        {
            var entry = archive.ListFiles().SingleOrDefault(candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
            if (entry is not null)
            {
                archived = archive.ExtractBounded(entry, Bs6SceneModelReader.MaximumSourceBytes);
            }
        }

        var loosePath = Path.Combine(gameData, name);
        Assert.True(archived is not null ^ File.Exists(loosePath),
            name + " must be in BS6.BSA or loose in GAMEDATA, not both or neither");
        var bytes = archived ?? await File.ReadAllBytesAsync(loosePath, Token);

        await using var companions = ClassicModelCompanions.OpenDataRoots([gameData],
            Bs6SceneMemory.MeshCompanionAllowance);
        var source = new BattlespireWorldAssetSource(name, bytes);
        var item = new ModelSourceItem(source, source.Entry);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            using var input = new MemoryStream(bytes, false);
            var options = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClassicExportLight.AppOption] = ClassicExportLight.GameValue
            };
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, options,
                companions.ResolveAsync, ModelReadPurpose.Conversion);
            var document = new Bs6SceneModelReader().Read(item, context, Token).Document;
            SceneValidation.ValidateStructure(document, Token);
            return document;
        }
        finally
        {
            await cache.DisposeAsync();
            await source.DisposeAsync();
        }
    }

    /// <summary>The PNG an image carries: a derived image's payload, else its standard payload.</summary>
    private static byte[] Png(SceneImage image)
    {
        var source = Assert.IsType<SceneImageSource>(image.Source);
        var payload = source.Origin == SceneImageOrigin.Derived
            ? source.Derivation?.Payload
            : source.StandardPayload?.Payload ?? source.Derivation?.Payload;
        return Assert.IsType<SceneImagePayload>(payload).CopyContent();
    }

    private static JsonDocument Lighting(ModelDocument document)
    {
        return JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
    }
}
