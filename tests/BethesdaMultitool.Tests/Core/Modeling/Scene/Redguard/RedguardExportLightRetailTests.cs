using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Redguard export light (LIT-EXPORT stage 1, design 2.3, 5 and 7) on the
///     retail Steam install, pinned only to committed figures: ISLAND's terrain is 130,050 triangles (255 x 255 cells, two
///     triangles each; docs/formats/redguard-rg-exe-scape-shading-20261010.md section 5 and the walk notes), and the world
///     view draws it as 980 variants under world 1, 1,181 under world 27 and 1,279 under world 28 (the same doc, section
///     8's table); world 1 wraps 107 polygons, worlds 27 and 28 none (<c>RedguardScapeShadingRetailTests</c>);
///     world 1's flat ground is row 61 through SHADE.000 over island.COL, world 28's row 26 through SHADE.028 over sunset.COL
///     (the same tests' pixel checks); world 27 draws through SHADE.010 (their remarks); WORLD.INI registers HIDEOUT
///     never (docs/formats/reference/redguard.md).
/// </summary>
/// <remarks>
///     The rows' digest the design names is not pinned: no committed figure holds it.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardExportLightRetailTests
{
    /// <summary>ISLAND's terrain triangles (255 x 255 cells, two each).</summary>
    private const int IslandTriangles = 130_050;

    /// <summary>The polygons whose 32-bit product wraps on ISLAND under world 1 (each one or two triangles).</summary>
    private const int IslandWorld1Wrapped = 107;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     ISLAND read as a file exports under its plan world, world 1: the world view's 980 variants, every one unlit and
    ///     sampled Nearest; record 1's row-61 variant is SHADE.000 row 61 of the record's frame 0 over island.COL; the light
    ///     row is first, names world 1, SHADE.000 and island.COL, counts the 130,050 triangles with those of the 107 wrapped
    ///     polygons (107 to 214 triangles) without a proved bound, so it is Degraded. Near misses: the raw read (no
    ///     variant), the wrapped triangles counted exact (0 without a bound), another world (another count).
    /// </summary>
    [Fact]
    public void Island_FileRead_ExportsUnderItsPlanWorld1()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RedguardSceneRetailSupport.RequireRoot();
        var path = RedguardSceneRetailSupport.RequirePath(root, "maps/ISLAND.RGM");

        var document = Read(root, path, new RedguardSceneModelReader());

        var materials = TerrainMaterials(document);
        Assert.Equal(980, materials.Count);
        Assert.All(materials, material =>
        {
            Assert.True(material.Unlit, material.Name);
            Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest), document.Samplers[material.Texture!.Value.SamplerIndex]);
        });
        var raw = RecordFrame0(root, 1);
        var shade = Art(root, "SHADE.000");
        Assert.Equal(raw.Select(index => shade[61 * 256 + index]).ToArray(),
            Pixels(document, materials, "TEXTURE.302#1 row 61", Art(root, "island.col").AsSpan(8, 768).ToArray()));

        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        var text = Text(row);
        Assert.Contains("(Redguard ISLAND under WORLD.INI world 1 (the plan world", text, StringComparison.Ordinal);
        Assert.Contains("), SHADE.000, island.COL: ", text, StringComparison.OrdinalIgnoreCase);
        var (exact, unsupported) = Counts(text);
        Assert.Equal(IslandTriangles, exact + unsupported);
        Assert.InRange(unsupported, IslandWorld1Wrapped, 2 * IslandWorld1Wrapped);
        Assert.EndsWith("Outcome Degraded.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ISLAND's world 27 and world 28 entries export under their own world (the Maps entry's world, through
    ///     <see cref="RedguardWorldTerrainLight.ExportReader" />): 1,181 and 1,279 variants, SHADE.010 and SHADE.028, nothing
    ///     wrapped, so every one of the 130,050 triangles is exact and the row is Information; world 28's record 1 flat
    ///     ground is SHADE.028 row 26 over sunset.COL, not the plan world's island.COL. Near miss: always the plan world
    ///     (980 variants, SHADE.000).
    /// </summary>
    [Theory]
    [InlineData(27, 1_181, "SHADE.010")]
    [InlineData(28, 1_279, "SHADE.028")]
    public void Island_WorldEntry_ExportsUnderItsOwnWorld(int world, int variants, string shadeName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RedguardSceneRetailSupport.RequireRoot();
        var install = RedguardWorldInstall.Open(root);
        var catalog = RedguardWorldCatalogBuilder.Build(install, install.ReadRegistry(), 0, Token);
        var map = catalog.Maps["ISLAND"];
        var entry = catalog.Documents[RedguardWorldIds.MapWorld("ISLAND", world)];
        Assert.Equal(world, entry.WorldIndex);

        var document = Read(root, map.File.FullPath, RedguardWorldTerrainLight.ExportReader(entry, map));

        var materials = TerrainMaterials(document);
        Assert.Equal(variants, materials.Count);
        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        var text = Text(row);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"(Redguard ISLAND under WORLD.INI world {world} (the world of this entry"), text,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("), " + shadeName + ", ", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((IslandTriangles, 0), Counts(text));
        if (world == 28)
        {
            Assert.Contains(", sunset.COL: ", text, StringComparison.OrdinalIgnoreCase);
            var raw = RecordFrame0(root, 1);
            var shade = Art(root, "SHADE.028");
            Assert.Equal(raw.Select(index => shade[26 * 256 + index]).ToArray(),
                Pixels(document, materials, "TEXTURE.302#1 row 26", Art(root, "sunset.col").AsSpan(8, 768).ToArray()));
        }
    }

    /// <summary>
    ///     HIDEOUT, which no WORLD.INI world registers, exports with its raw texels and the not-applied row first, word for
    ///     word. Near miss: lighting it under some other world (a baked row, a shaded terrain note).
    /// </summary>
    [Fact]
    public void Hideout_Unregistered_ExportsRawWithTheRow()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RedguardSceneRetailSupport.RequireRoot();
        var path = RedguardSceneRetailSupport.RequirePath(root, "maps/HIDEOUT.RGM");

        var document = Read(root, path, new RedguardSceneModelReader());

        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        Assert.Equal("The game's light is not applied: " + ClassicExportLight.NoWorldReason + ".", Text(row));
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code is RedguardSceneDiagnostics.TerrainShaded or ClassicExportLight.BakedCode);
    }

    /// <summary>Reads one retail map as a <c>--light game</c> conversion through the install's companions.</summary>
    private static ModelDocument Read(string root, string path, RedguardSceneModelReader reader)
    {
        var bytes = File.ReadAllBytes(path);
        var companions = ClassicModelCompanions.OpenDataRoots([root], RedguardSceneMemory.CompanionEntryBytes);
        var source = new InMemoryAssetSource("redguard-export-light");
        var item = new ModelSourceItem(source, source.Add("maps/" + Path.GetFileName(path), bytes));
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ClassicExportLight.AppOption] = ClassicExportLight.GameValue
        };
        using var input = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, options,
                companions.ResolveAsync, ModelReadPurpose.Conversion);
            var document = reader.Read(item, context, Token).Document;
            SceneValidation.ValidateStructure(document, Token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The light row's exact and without-a-bound triangle counts.</summary>
    private static (int Exact, int Unsupported) Counts(string text)
    {
        var match = Regex.Match(text, @"Triangles: (\d+) exact, 0 approximated .*?, (\d+) without a proved bound");
        Assert.True(match.Success, text);
        return (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>The distinct materials of the terrain's primitives.</summary>
    private static List<SceneMaterial> TerrainMaterials(ModelDocument document)
    {
        var helper = Assert.Single(document.Nodes, static node => node.Name == "terrain");
        var ground = document.Nodes[Assert.Single(helper.Children)];
        return document.Meshes[ground.MeshIndex!.Value].Primitives
            .Select(primitive => document.Materials[primitive.MaterialIndex!.Value]).Distinct().ToList();
    }

    /// <summary>A variant's PNG indices, after checking its palette.</summary>
    private static byte[] Pixels(ModelDocument document, List<SceneMaterial> materials, string name, byte[] rgb)
    {
        var material = Assert.Single(materials, candidate => candidate.Name == name);
        var png = document.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
        return XnGineTextureTestSupport.Indices(png);
    }

    private static byte[] Art(string root, string name)
    {
        return File.ReadAllBytes(RedguardSceneRetailSupport.RequirePath(root, "3dart/" + name));
    }

    /// <summary>TEXTURE.302 record <paramref name="record" />'s frame 0, read by the TEXTURE parser (not the shading).</summary>
    private static byte[] RecordFrame0(string root, int record)
    {
        return DaggerfallTextureFile.Parse(Art(root, "TEXTURE.302"), "TEXTURE.302").Records[record].Frames[0].Indices;
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
