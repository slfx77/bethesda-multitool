using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Arena export light (LIT-EXPORT stage 1, <see cref="ArenaSceneExport" />)
///     on the retail install, one level read at a time for a conversion and lowered by <see cref="ClassicExportLight" />.
/// </summary>
/// <remarks>
///     <para>
///         Every pinned figure is a committed one: START.MIF is one interior level lit in the state <c>interior</c> over the
///         retail NORMAL.LGT, whose row 0 is the identity at all 256 indices; 40852494.MIF level 0 (ELDEN1.INF) is a fog
///         interior whose rows 13 to 15 and flats' rows 13 and 14 are all 0x64 and whose walls' only light is the player's
///         (<c>ArenaPaletteLightRetailTests</c>); the retail install holds 550 maps of 726 levels
///         (<c>ArenaSceneRetailTests</c>). What no document measures (the design's O2: how much of each retail interior the
///         level lights reach, the variant counts, the exact, approximated and unsupported triangles) is printed by the
///         census (<see cref="WritesTheInteriorLightCensus" />, explicit), never asserted.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaExportLightRetailTests
{
    private const int RetailMaps = 550;
    private const int RetailLevels = 726;

    /// <summary>The census's JSON layout.</summary>
    private static readonly JsonSerializerOptions CensusJson = new() { WriteIndented = true };

    /// <summary>
    ///     START.MIF exported in D1 look (a): every shaded face (walls, floors, ceilings, flats) bakes at row 0, which the
    ///     retail NORMAL.LGT maps to itself, so every texel of every shaded variant is the base image's own color; every
    ///     triangle is exact and no drawn primitive keeps a programmed material. ⛔ Near miss: look (b), whose faces beyond
    ///     the level's lights bake at row 13, the one color 0x70.
    /// </summary>
    [Fact]
    public async Task StartMif_NearPlayer_DrawsTheRawTexels_Exactly()
    {
        var root = RetailRoot();
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var bytes = library.ReadFile("START.MIF", out _);
        Assert.NotNull(bytes);

        var document = ReadLevel(bytes, "START.MIF", 0, new ArenaSceneExport(ArenaSceneDungeonLook.NearPlayer),
            companions.ResolveAsync);

        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        Assert.Contains("state interior", Text(row), StringComparison.Ordinal);
        var shaded = ShadedVariants(document);
        Assert.NotEmpty(shaded);
        foreach (var variant in shaded)
        {
            Assert.Equal(0, variant.Row);
            AssertEveryTexel(variant, index => variant.Base.Palette[index]);
        }

        Assert.All(Drawn(document), primitive =>
            Assert.Null(document.Materials[primitive.MaterialIndex!.Value].Source?.PaletteLight));
    }

    /// <summary>
    ///     40852494.MIF level 0, a fog interior, exported in D1 look (b): it has no level light, so every shaded face bakes
    ///     at row 13 or above and every texel of every shaded variant is PAL.COL's 0x64, the uniform gray the design states
    ///     for a lantern-free fog dungeon. ⛔ Near miss: look (a), whose row 0 keeps FOG.LGT's identity entries (149 of
    ///     256), so the texels differ.
    /// </summary>
    [Fact]
    public async Task FogInterior_LevelLightsOnly_IsOneGray()
    {
        var root = RetailRoot();
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var bytes = library.ReadFile("40852494.MIF", out _);
        Assert.NotNull(bytes);

        var document = ReadLevel(bytes, "40852494.MIF", 0,
            new ArenaSceneExport(ArenaSceneDungeonLook.LevelLightsOnly), companions.ResolveAsync);

        Assert.Equal(ClassicExportLight.BakedCode, document.Diagnostics[0].Code);
        Assert.Contains("fog-interior", Text(document.Diagnostics[0]), StringComparison.Ordinal);
        var shaded = ShadedVariants(document);
        Assert.NotEmpty(shaded);
        foreach (var variant in shaded)
        {
            Assert.InRange(variant.Row, 13, 15);
            AssertEveryTexel(variant, _ => variant.Base.Palette[ArenaScenePaletteLight.FogFogColor]);
        }
    }

    /// <summary>
    ///     Writes the census (explicit; asserts only the committed 550 maps and 726 levels) the design's O2 and O3 ask for:
    ///     every retail map level (loose shadowing archived) read as its own document for an export in D1 look (b), the
    ///     level's lights only. Per interior level: its state, whether it was lit (else why), its shaded triangles as
    ///     drawn, those whose baked row is below 13 (the share the level's lights reach), the baked rows' histogram, the
    ///     distinct variants and the light row (exact, approximated and unsupported counts); exteriors read as files are
    ///     counted apart (they have no sky moment). Written to
    ///     <c>TestOutput/arena-export-light-census-&lt;yyyymmdd&gt;/census.json</c> and printed.
    /// </summary>
    [Fact(Explicit = true)]
    [Trait("Category", TestCategories.Tool)]
    public async Task WritesTheInteriorLightCensus()
    {
        var root = RetailRoot();
        var token = TestContext.Current.CancellationToken;
        var files = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var archive = ArchiveReader.Open(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)))
        {
            foreach (var entry in archive.ListFiles())
            {
                if (entry.Name.EndsWith(".MIF", StringComparison.OrdinalIgnoreCase))
                {
                    files.TryAdd(entry.Name, archive.ExtractBounded(entry, ArenaSceneFormat.MaximumSourceBytes));
                }
            }
        }

        foreach (var loose in Directory.EnumerateFiles(root))
        {
            if (loose.EndsWith(".MIF", StringComparison.OrdinalIgnoreCase))
            {
                files[Path.GetFileName(loose)] = await File.ReadAllBytesAsync(loose, token);
            }
        }

        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        var levels = new JsonArray();
        var (maps, total, exteriors, lit, shadedAll, reachedAll) = (0, 0, 0, 0, 0L, 0L);
        foreach (var (name, bytes) in files)
        {
            token.ThrowIfCancellationRequested();
            maps++;
            var map = ArenaMifSceneSource.Read(bytes, name, token).Map;
            for (var index = 0; index < map.Levels.Count; index++)
            {
                total++;
                var level = map.Levels[index];
                if (ArenaFlatRules.IsExterior(ArenaLevelLibrary.KindOf(level), level.Map2.Length > 0))
                {
                    exteriors++;
                    continue;
                }

                var record = new JsonObject { ["map"] = name, ["level"] = index };
                levels.Add((JsonNode)record);
                ModelDocument document;
                try
                {
                    document = ReadLevel(bytes, name, index, new ArenaSceneExport(ArenaSceneDungeonLook.LevelLightsOnly),
                        companions.ResolveAsync);
                }
                catch (Exception error) when (error is InvalidDataException or NotSupportedException or
                                                  ArgumentException or InvalidOperationException)
                {
                    record["error"] = error.Message;
                    continue;
                }

                var first = document.Diagnostics[0];
                record["row"] = Text(first);
                if (first.Code != ClassicExportLight.BakedCode)
                {
                    record["lit"] = false;
                    continue;
                }

                lit++;
                var histogram = new SortedDictionary<int, long>();
                var (shaded, reached) = (0L, 0L);
                var variants = new HashSet<string>(StringComparer.Ordinal);
                foreach (var primitive in Drawn(document))
                {
                    if (ShadedVariant(document, primitive.MaterialIndex!.Value) is not { } variant)
                    {
                        continue;
                    }

                    var triangles = primitive.Indices.Count / 3;
                    variants.Add(document.Materials[primitive.MaterialIndex.Value].Name);
                    histogram[variant.Row] = histogram.GetValueOrDefault(variant.Row) + triangles;
                    shaded += triangles;
                    reached += variant.Row < ArenaScenePaletteLight.ShadedUnlit ? triangles : 0;
                }

                shadedAll += shaded;
                reachedAll += reached;
                record["lit"] = true;
                record["state"] = State(document);
                record["shadedTriangles"] = shaded;
                record["reachedTriangles"] = reached;
                record["reachedShare"] = shaded == 0 ? null : Math.Round((double)reached / shaded, 4);
                record["shadedVariants"] = variants.Count;
                record["rows"] = new JsonObject(histogram.Select(static pair =>
                    new KeyValuePair<string, JsonNode?>(pair.Key.ToString(CultureInfo.InvariantCulture), pair.Value)));
            }
        }

        var census = new JsonObject
        {
            ["design"] = "TestOutput/owner-followups-20261111/LIT-EXPORT/design/DESIGN.md, O2 and O3 (D1 look (b))",
            ["maps"] = maps,
            ["levels"] = total,
            ["exteriorsByFile"] = exteriors,
            ["interiorsLit"] = lit,
            ["shadedTriangles"] = shadedAll,
            ["reachedTriangles"] = reachedAll,
            ["interiors"] = levels
        };
        var directory = Path.Combine(SourceContract.RepoRoot, "TestOutput",
            "arena-export-light-census-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "census.json");
        await File.WriteAllTextAsync(path, census.ToJsonString(CensusJson), token);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{maps} maps, {total} levels, {exteriors} exteriors read as files, {lit} interiors lit; the level lights " +
            $"reach {reachedAll} of {shadedAll} shaded triangles. Census written to {path}"));
        Assert.Equal(RetailMaps, maps);
        Assert.Equal(RetailLevels, total);
    }

    /// <summary>A shaded variant a primitive draws: its row, its decoded PNG and its source material's base image.</summary>
    /// <param name="Row">The row the variant names.</param>
    /// <param name="Image">The variant's decoded PNG.</param>
    /// <param name="Base">The source material's base (legacy) PNG, decoded.</param>
    /// <param name="TransparentIndex">The program's transparent index, or null.</param>
    private sealed record Variant(int Row, ScenePaletteIndexImage Image, ScenePaletteIndexImage Base, int? TransparentIndex);

    /// <summary>Every distinct shaded variant the nodes draw.</summary>
    private static List<Variant> ShadedVariants(ModelDocument document)
    {
        var seen = new HashSet<int>();
        var variants = new List<Variant>();
        foreach (var primitive in Drawn(document))
        {
            var material = primitive.MaterialIndex!.Value;
            if (seen.Add(material) && ShadedVariant(document, material) is { } variant)
            {
                variants.Add(variant);
            }
        }

        return variants;
    }

    /// <summary>
    ///     The variant a material is, when the bake made it from a shaded program (one whose row is not raw): its label is
    ///     <c>&lt;source material&gt; row &lt;row&gt;</c> and the source material, which the lowering keeps in the list, still
    ///     carries the program. Null for any other material.
    /// </summary>
    private static Variant? ShadedVariant(ModelDocument document, int materialIndex)
    {
        var material = document.Materials[materialIndex];
        var cut = material.Name.LastIndexOf(" row ", StringComparison.Ordinal);
        if (material.Source is not null || cut < 0 ||
            !int.TryParse(material.Name.AsSpan(cut + 5), NumberStyles.None, CultureInfo.InvariantCulture, out var row) ||
            material.Texture is not { } binding)
        {
            return null;
        }

        var sourceName = material.Name[..cut];
        var source = document.Materials.FirstOrDefault(candidate =>
            candidate.Name == sourceName && candidate.Source?.PaletteLight is not null);
        if (source?.Source?.PaletteLight is not { } program || program.Row.RawFrom is not null ||
            source.Texture is not { } sourceBinding)
        {
            return null;
        }

        return new Variant(row, ScenePaletteIndexImage.Decode(document.Images[binding.ImageIndex].LegacyContent),
            ScenePaletteIndexImage.Decode(document.Images[sourceBinding.ImageIndex].LegacyContent),
            program.TransparentIndex);
    }

    /// <summary>Every primitive a node draws, once per drawing node.</summary>
    private static IEnumerable<ScenePrimitive> Drawn(ModelDocument document)
    {
        return document.Nodes.Where(static node => node.MeshIndex is not null)
            .SelectMany(node => document.Meshes[node.MeshIndex!.Value].Primitives)
            .Where(static primitive => primitive.MaterialIndex is not null);
    }

    /// <summary>Every opaque texel of a variant: its palette entry at each index it holds equals the expected color.</summary>
    private static void AssertEveryTexel(Variant variant, Func<int, ScenePaletteEntry> expected)
    {
        foreach (var index in variant.Image.Indices.ToArray().Distinct())
        {
            if (index == variant.TransparentIndex)
            {
                continue;
            }

            Assert.Equal(expected(index) with { A = 255 }, variant.Image.Palette[index] with { A = 255 });
        }
    }

    /// <summary>The state the shared read lit the level in, from its palette light native row.</summary>
    private static string? State(ModelDocument document)
    {
        var row = document.NativeStates.FirstOrDefault(static state => state.Kind == ArenaScenePaletteLight.RowKind);
        return row is null ? null : JsonNode.Parse(row.PayloadJson)?["state"]?.GetValue<string>();
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static string RetailRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return root;
    }

    /// <summary>One level of a map read as its own document for a conversion with an export's request, then lowered.</summary>
    private static ModelDocument ReadLevel(byte[] bytes, string name, int level, ArenaSceneExport export,
        ModelCompanionResolver resolver)
    {
        var token = TestContext.Current.CancellationToken;
        var source = new InMemoryAssetSource("arena-export-light-retail");
        var item = new ModelSourceItem(source, source.Add(name, bytes));
        using var stream = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = ArenaSceneReading.WithCancellationAwareResolver(new ModelReadContext(item, stream, cache,
                ModelNativeDetail.Metadata, null, resolver, ModelReadPurpose.Conversion));
            var mif = ArenaMifSceneSource.Read(bytes, name, token);
            var inputs = ArenaMifSceneModelReader.CreateInputs(mif, name, item.Reference, ModelNativeDetail.Metadata,
                level) with { Light = export.Request };
            var (document, levels) = ArenaSceneReading.Read(item, context, ArenaSceneTextureCodec.Instance, inputs,
                token);
            return export.Lower(document, mif.Map, levels, token);
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
