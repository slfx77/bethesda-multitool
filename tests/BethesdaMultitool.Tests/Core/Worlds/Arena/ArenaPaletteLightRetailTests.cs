using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Arena world view's palette light programs (adoption 7.2) on the retail
///     Steam install, through the world source with a registry attached, as Explore &gt; Maps opens it.
/// </summary>
/// <remarks>
///     The figures are independent of the programs: the retail NORMAL.LGT's rows as the light doc measures them (row 0
///     the identity; 43 indices never remapped, 0..15 among them), the unlit read's vertex count, and the city's sky
///     colors, the retail FOG.LGT's row 0 (149 identity entries). The census tool
///     (<see cref="WritesTheLightAndPaletteEntryCensus" />, explicit) writes the design's two open counts: the lights each
///     level registers and which scene textures hold indices 0x71 and 1 to 8, over the map levels, the generated cities and
///     their wilderness windows, interiors kept apart from exteriors.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaPaletteLightRetailTests
{
    /// <summary>The census's JSON layout.</summary>
    private static readonly JsonSerializerOptions CensusJson = new() { WriteIndented = true };

    /// <summary>
    ///     START.MIF, an interior, is lit: its programs validate, its environment is the interior state over the retail
    ///     NORMAL.LGT (row 0 the identity, rows 13 to 15 0x70), every wall primitive carries the inner-side stream, and
    ///     the lit model holds exactly the unlit model's vertices. ⛔ Near miss: unwelded triangles (three vertices each).
    /// </summary>
    [Fact]
    public async Task Start_IsLitByTheInteriorState_WithNoAddedVertex()
    {
        var root = RetailRoot();
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        var lit = await ModelAsync(root, registry, "arena/mif/START.MIF", token);
        var unlit = await ModelAsync(root, null, "arena/mif/START.MIF", token);

        var programs = lit.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().ToArray();
        Assert.NotEmpty(programs);
        var environment = registry.Resolve(Assert.Single(programs.Select(static program => program.Environment)
            .Distinct()));
        Assert.NotNull(environment);
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(lit, id => id == environment.Id ? environment : null));
        Assert.Equal("interior", Assert.Single(environment.States).Id);
        var table = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.LightTableId, 0));
        for (var index = 0; index < 256; index++)
        {
            Assert.Equal(index, table.IndexAt(0, index));
            Assert.Equal(0x70, table.IndexAt(13, index));
            Assert.Equal(0x70, table.IndexAt(15, index));
        }

        foreach (var primitive in lit.Meshes.SelectMany(static mesh => mesh.Primitives))
        {
            if (primitive.MaterialIndex is not { } material ||
                lit.Materials[material].Source?.PaletteLight?.Row.Evaluation != ScenePaletteLightEvaluation.Vertex)
            {
                continue;
            }

            var stream = Assert.Single(primitive.Attributes,
                static attribute => attribute.Name == ArenaScenePaletteLight.InnerSideStream);
            Assert.Equal(primitive.Vertices.Count, stream.Count);
        }

        var vertices = lit.Meshes.SelectMany(static mesh => mesh.Primitives).Sum(static primitive => primitive.Vertices.Count);
        Assert.Equal(unlit.Meshes.SelectMany(static mesh => mesh.Primitives).Sum(static primitive => primitive.Vertices.Count),
            vertices);
        Assert.NotEqual(lit.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Sum(static primitive => primitive.Indices.Count), vertices);
    }

    /// <summary>
    ///     Solitude (2:0) at the default noon in clear weather is drawn raw: every program is the raw row, and the palette
    ///     carries the sky renderer's black window 0x71 and its entries 1 to 8. ⛔ Near miss: PAL.COL's retail 0x71, which is
    ///     not black (the sky lane's A11).
    /// </summary>
    [Fact]
    public async Task Solitude_ByClearNoon_IsRawWithTheSkysEntries()
    {
        var root = RetailRoot();
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        await using var source = ArenaWorldSource.Open(root, 1);
        source.AttachPaletteLights(environment => registry.Register(1, environment));
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Location(2, 0), out var entry));
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        var sky = Assert.IsType<ArenaSkyRenderer>(scene.Sky);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);
        Assert.NotNull(model);

        var programs = model.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().ToArray();
        Assert.NotEmpty(programs);
        Assert.All(programs, static program => Assert.Equal(0, program.Row.RawFrom));
        var environment = registry.Resolve(programs[0].Environment);
        Assert.NotNull(environment);
        Assert.Equal("clear-day", Assert.Single(environment.States).Id);
        var palette = Assert.Single(environment.Palettes);
        var window = sky.Colors[ArenaSkyRules.WindowColorIndex];
        Assert.Equal(new ScenePaletteEntry(0, 0, 0, 255), palette.Overrides[ArenaSkyRules.WindowColorIndex]);
        Assert.Equal(0xFF000000u, window);
        Assert.NotEqual(palette.Overrides[ArenaSkyRules.WindowColorIndex],
            palette.Base.Entries[ArenaSkyRules.WindowColorIndex] with { A = 255 });
        for (var index = 1; index <= 8; index++)
        {
            var color = sky.Colors[index];
            Assert.Equal(new ScenePaletteEntry((byte)(color & 0xFF), (byte)((color >> 8) & 0xFF),
                (byte)((color >> 16) & 0xFF), 255), palette.Overrides[index]);
        }
    }

    /// <summary>
    ///     40852494.MIF level 0 (ELDEN1.INF, <c>*CEILING 150 384 1</c>) is a fog interior: its state is
    ///     <c>fog-interior</c>, its light table is the retail FOG.LGT (row 0 holds 149 identity entries, the light doc's
    ///     count) with rows 13 to 15 all 0x64, the flats' table rebuilt (row 13 all 0x64), and the walls' only light is the
    ///     player's 640. ⛔ Near miss: NORMAL.LGT, whose row 0 is the identity at all 256 indices
    ///     (<see cref="Start_IsLitByTheInteriorState_WithNoAddedVertex" />).
    /// </summary>
    [Fact]
    public async Task FogInterior_ReadsTheRetailFogLgt()
    {
        var root = RetailRoot();
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        await using var source = ArenaWorldSource.Open(root, 7);
        source.AttachPaletteLights(environment => registry.Register(7, environment));
        await source.LoadCatalogAsync(token);
        var model = await source.LoadModelAsync(ArenaWorldIds.MifLevel("40852494.MIF", 0), token);
        Assert.NotNull(model);

        var program = model.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().First();
        var environment = registry.Resolve(program.Environment);
        Assert.NotNull(environment);
        Assert.Equal("fog-interior", Assert.Single(environment.States).Id);
        var table = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.LightTableId, 0));
        var identity = 0;
        for (var index = 0; index < 256; index++)
        {
            identity += table.IndexAt(0, index) == index ? 1 : 0;
            Assert.Equal(0x64, table.IndexAt(13, index));
            Assert.Equal(0x64, table.IndexAt(15, index));
        }

        Assert.Equal(149, identity);
        var flats = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.FlatTableId, 0));
        Assert.Equal(0x64, flats.IndexAt(13, 0));
        Assert.Equal(0x64, flats.IndexAt(14, 15));
        Assert.True(environment.TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var walls));
        Assert.Equal(640.0, Assert.Single(walls!.Lights).Radius);
    }

    /// <summary>
    ///     Writes the census (explicit; asserts nothing) of every map level, generated city and wilderness window the
    ///     catalog holds (random dungeons, interiors on RANDOM1.MIF's tiles, are left out): per document its group
    ///     (<c>interior</c>, <c>exterior</c> for a city or wilderness window, <c>exterior-by-file</c> for a map level read
    ///     with no moment), the Inspection's lighting line from the model returned, its state, the lights it declares, the
    ///     lamps among them and the lights the state lists, its programmed materials, and the texels of palette index 0x71
    ///     and of 1 to 8 over EVERY scene image (source-form images included, each distinct PNG once); then, per group, every
    ///     texture holding those indices. The sky lane's O-5 / CL-N7 counts are the <c>exterior</c> group's; the city lamp
    ///     count its documents' lamps. Written to <c>TestOutput/arena-palette-light-census-&lt;yyyymmdd&gt;/census.json</c>.
    /// </summary>
    [Fact(Explicit = true)]
    [Trait("Category", TestCategories.Tool)]
    public async Task WritesTheLightAndPaletteEntryCensus()
    {
        var root = RetailRoot();
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        await using var source = ArenaWorldSource.Open(root, 2);
        source.AttachPaletteLights(environment => registry.Register(2, environment));
        await source.LoadCatalogAsync(token);
        var catalog = Assert.IsType<ArenaWorldCatalogResult>(source.CatalogResult);
        var documents = catalog.Documents.Values
            .Where(static document => document.Kind is ArenaWorldDocumentKind.MifLevel or ArenaWorldDocumentKind.City
                or ArenaWorldDocumentKind.Wilderness)
            .OrderBy(static document => document.Id, StringComparer.Ordinal).ToList();
        var levels = new JsonArray();
        var groups = new SortedDictionary<string, SortedDictionary<string, (int Window, int Sky)>>(StringComparer.Ordinal);
        foreach (var document in documents)
        {
            ModelDocument? model;
            try
            {
                model = await source.LoadModelAsync(document.Id, token);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException)
            {
                levels.Add((JsonNode)new JsonObject { ["document"] = document.Id, ["error"] = error.Message });
                continue;
            }

            if (model is null)
            {
                continue;
            }

            var row = model.NativeStates.FirstOrDefault(static state => state.Kind == ArenaScenePaletteLight.RowKind);
            var payload = row is null ? null : JsonNode.Parse(row.PayloadJson);
            var drawn = payload?["drawn"]?.GetValue<bool>() == true;
            var state = drawn ? payload!["state"]?.GetValue<string>() : null;
            var group = Group(document.Kind, state);
            if (!groups.TryGetValue(group, out var textures))
            {
                textures = new SortedDictionary<string, (int Window, int Sky)>(StringComparer.Ordinal);
                groups.Add(group, textures);
            }

            var (window, sky) = SkyEntryTexels(model, textures);
            levels.Add((JsonNode)new JsonObject
            {
                ["document"] = document.Id,
                ["kind"] = document.Kind.ToString(),
                ["group"] = group,
                ["lighting"] = ArenaPaletteLightEnvironment.Describe(model),
                ["state"] = state,
                ["declaredLights"] = payload?["declaredLights"]?.GetValue<int>(),
                ["lamps"] = payload?["lights"]?.AsArray().Count(static light => light?["lamp"]?.GetValue<bool>() == true),
                ["levelLights"] = payload?["levelLights"]?.GetValue<int>(),
                ["materials"] = payload?["materials"]?.DeepClone(),
                ["windowTexels"] = window,
                ["skyEntryTexels"] = sky
            });
        }

        var byGroup = new JsonObject();
        foreach (var (group, textures) in groups)
        {
            byGroup[group] = new JsonObject(textures.Select(static pair => new KeyValuePair<string, JsonNode?>(pair.Key,
                new JsonObject { ["window"] = pair.Value.Window, ["sky"] = pair.Value.Sky })));
        }

        var census = new JsonObject
        {
            ["design"] = "TestOutput/shared-classic-lighting-20261027/DESIGN.md section 7.2 (Bucket B census)",
            ["documents"] = levels,
            ["texturesWithSkyEntries"] = byGroup
        };
        var directory = Path.Combine(SourceContract.RepoRoot, "TestOutput",
            "arena-palette-light-census-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "census.json");
        await File.WriteAllTextAsync(path, census.ToJsonString(CensusJson), token);
        TestContext.Current.TestOutputHelper?.WriteLine("Census written to " + path);
    }

    /// <summary>A census document's group: interiors apart from exteriors, an exterior opened by file apart from both.</summary>
    private static string Group(ArenaWorldDocumentKind kind, string? state)
    {
        if (kind != ArenaWorldDocumentKind.MifLevel)
        {
            return "exterior";
        }

        return state is "interior" or "fog-interior" ? "interior" : "exterior-by-file";
    }

    /// <summary>
    ///     The texels of palette index 0x71 and of 1 to 8 over every image of a model (each distinct PNG once), adding each
    ///     image that holds any to <paramref name="textures" /> (the most texels any document shows).
    /// </summary>
    private static (int Window, int Sky) SkyEntryTexels(ModelDocument model,
        SortedDictionary<string, (int Window, int Sky)> textures)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var (window, sky) = (0, 0);
        foreach (var image in model.Images)
        {
            if (IndexImage(image) is not { } indices || !seen.Add(indices.PngSha256))
            {
                continue;
            }

            var (imageWindow, imageSky) = (0, 0);
            foreach (var index in indices.Indices)
            {
                imageWindow += index == ArenaSkyRules.WindowColorIndex ? 1 : 0;
                imageSky += index is >= 1 and <= 8 ? 1 : 0;
            }

            if (imageWindow + imageSky == 0)
            {
                continue;
            }

            window += imageWindow;
            sky += imageSky;
            var known = textures.GetValueOrDefault(image.Name);
            textures[image.Name] = (Math.Max(known.Window, imageWindow), Math.Max(known.Sky, imageSky));
        }

        return (window, sky);
    }

    /// <summary>An image's palette indices: its standard payload's PNG, else its legacy PNG; null when it holds none.</summary>
    private static ScenePaletteIndexImage? IndexImage(SceneImage image)
    {
        try
        {
            if (image.Source?.StandardPayload is { } standard)
            {
                return ScenePaletteIndexImage.Decode(standard.Payload.CopyContent());
            }

            return image.LegacyContent.IsEmpty ? null : ScenePaletteIndexImage.Decode(image.LegacyContent);
        }
        catch (InvalidDataException)
        {
            return null;
        }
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

    /// <summary>An entry's model through a fresh source, attached to the registry when one is given.</summary>
    private static async Task<ModelDocument> ModelAsync(string root, ClassicPaletteLightRegistry? registry,
        string entryId, CancellationToken token)
    {
        await using var source = ArenaWorldSource.Open(root, 5);
        if (registry is not null)
        {
            source.AttachPaletteLights(environment => registry.Register(5, environment));
        }

        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        var model = await source.Content.LoadModelAsync(Assert.Single(scene.Document.Instances).ModelKey, token);
        return Assert.IsType<ModelDocument>(model);
    }
}
