using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Redguard scene reader's export light (LIT-EXPORT stage 1, <see cref="ClassicExportLight" />, design 2.3 and 5)
///     on the synthetic install of <see cref="RedguardSceneTerrainShadingTests" />: the map TEST registered by WORLD.INI
///     worlds 1 and 2 (ISLAND's worlds 1 and 28: world 1 test.COL, ambient 36, sun (-63000, 30000, -10000) x 28,
///     SHADE.000; world 2 dusk.COL, ambient 22, sun (-63000, 10000, -10000) x 16, SHADE.028), a flat WLD with one raised
///     corner (grid point (11, 21), 160 units) and record 1 at cell (3, 5). Every expected row, name and pixel below is the
///     one that test class already pins for the world view's read (from the independent Python walk
///     TestOutput/redguard-lit-terrain-20261010/scripts/synthetic.py), so the export is checked against the world view's
///     figures, never against its own output.
/// </summary>
/// <remarks>
///     <para>
///         World 1: five variants (record 0 rows 36, 56, 61 and unshaded, record 1 row 61) over 130,042 + 2 + 2 + 3 + 1 =
///         130,050 triangles, none wrapped (the flat product 30,000 x 65,536 x 28 is about 2^35.7, below the 2^39 wrap),
///         so the light row counts 130,050 exact and 0 without a proved bound. World 2: seven variants, flat ground on row 26
///         through SHADE.028 (10, 20, 30, 40 become 65, 75, 85, 95) over dusk.COL, also none wrapped.
///     </para>
///     <para>
///         The nonplanar cell (11, 21) is the control that can discriminate the closed form: RG.EXE draws its triangles
///         (a, d, c) and (a, c, b) on their own normals, world 1 rows 56 and unshaded, world 2 rows 23 and 46, where one
///         averaged normal per quad (the legacy builder's display rule, shading doc section 8) puts both on world 2's row 34.
///     </para>
/// </remarks>
public sealed class RedguardSceneModelReaderLightOptionTests
{
    private const string Registry =
        "[world]\n" +
        "world_map[1]=maps\\TEST.RGM\nworld_palette[1]=3dart\\test.COL\nworld_world[1]=maps\\TEST.WLD\n" +
        "world_ambient[1]=36\nworld_sun[1]=-63000, 30000, -10000, 28\nworld_shade[1]=0\n" +
        "world_map[2]=maps\\TEST.RGM\nworld_palette[2]=3dart\\dusk.COL\nworld_world[2]=maps\\TEST.WLD\n" +
        "world_ambient[2]=22\nworld_sun[2]=-63000, 10000, -10000, 16\nworld_shade[2]=28\n";

    /// <summary>A registry that registers another map only: TEST is unregistered and keeps its same-stem WLD.</summary>
    private const string OtherMapRegistry =
        "[world]\n" +
        "world_map[1]=maps\\OTHER.RGM\nworld_palette[1]=3dart\\test.COL\nworld_world[1]=maps\\TEST.WLD\n" +
        "world_ambient[1]=36\nworld_sun[1]=-63000, 30000, -10000, 28\nworld_shade[1]=0\n";

    /// <summary>The world view's error for a terrain light on any read but a Preview read (kept word for word).</summary>
    private const string PreviewOnlyError =
        "A Redguard terrain light is a world view's presentation and needs a Preview read; a conversion or an " +
        "inspection keeps the raw texels.";

    /// <summary>The raw (unshaded) terrain material names of the synthetic tile.</summary>
    private static readonly string[] RawTerrainMaterials = ["TEXTURE.302#0", "TEXTURE.302#1"];

    /// <summary>World 1's variants (as <see cref="RedguardSceneTerrainShadingTests" /> pins them).</summary>
    private static readonly string[] World1Variants =
    [
        "TEXTURE.302#0 row 36", "TEXTURE.302#0 row 56", "TEXTURE.302#0 row 61", "TEXTURE.302#0 unshaded",
        "TEXTURE.302#1 row 61"
    ];

    /// <summary>World 2's variants (as <see cref="RedguardSceneTerrainShadingTests" /> pins them).</summary>
    private static readonly string[] World2Variants =
    [
        "TEXTURE.302#0 row 22", "TEXTURE.302#0 row 23", "TEXTURE.302#0 row 26", "TEXTURE.302#0 row 29",
        "TEXTURE.302#0 row 46", "TEXTURE.302#0 row 49", "TEXTURE.302#1 row 26"
    ];

    /// <summary>Cell (11, 21)'s corners in the document frame: a (raised 160 units), b, c and d.</summary>
    private static readonly Vector3 CornerA = new(720_896, 40_960, -15_400_960);

    private static readonly Vector3 CornerB = new(786_432, 0, -15_400_960);

    private static readonly Vector3 CornerC = new(786_432, 0, -15_335_424);

    private static readonly Vector3 CornerD = new(720_896, 0, -15_335_424);

    /// <summary>The Nearest sampler the export's variants bind: the world view's wrap, Nearest both ways.</summary>
    private static readonly SceneSampler NearestRepeat = new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>The world view's terrain sampler (automatic filtering), unchanged.</summary>
    private static readonly SceneSampler AutomaticRepeat = new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     An export's terrain rows are RG.EXE's closed form per triangle: the nonplanar cell (11, 21) read as a file
    ///     (the plan world 1) puts (a, d, c) on row 56 and (a, c, b) unshaded; exported for world 2's entry it puts them on
    ///     rows 23 and 46. Near miss: the averaged-normal legacy row would put both of world 2's on row 34, which no
    ///     exported material carries (on a planar cell the two rules agree, so only this cell can tell them apart).
    /// </summary>
    [Fact]
    public void TerrainRow_IsTheClosedForm()
    {
        var file = Read(Install(), new RedguardSceneModelReader(), ClassicExportLight.GameValue);
        var entry = Read(Install(), RedguardSceneModelReader.ForExport(new RedguardSceneTerrainLight(2, "dusk")),
            ClassicExportLight.GameValue);

        var adc = new[] { CornerA, CornerD, CornerC };
        var acb = new[] { CornerA, CornerC, CornerB };
        Assert.Equal(adc, Assert.Single(Triangles(file, "TEXTURE.302#0 row 56")));
        Assert.Contains(Triangles(file, "TEXTURE.302#0 unshaded"), triangle => triangle.SequenceEqual(acb));
        Assert.Equal(adc, Assert.Single(Triangles(entry, "TEXTURE.302#0 row 23")));
        Assert.Equal(acb, Assert.Single(Triangles(entry, "TEXTURE.302#0 row 46")));
        Assert.DoesNotContain(entry.Materials, static material => material.Name == "TEXTURE.302#0 row 34");
    }

    /// <summary>
    ///     The world rule (design 2.3): a map read as a file exports under its plan world (world 1, test.COL, SHADE.000:
    ///     five variants); a Maps entry's export under that entry's world (world 2: seven variants, record 0's flat ground
    ///     row 26 drawn 65, 75, 85, 95 over dusk.COL); a map no world of a read WORLD.INI registers stays exactly the plain
    ///     read with the not-applied row first, and a map read with no WORLD.INI at all says WORLD.INI could not be read
    ///     (why, in parentheses) instead of claiming the map is unregistered. The light row names the world, its SHADE table and its palette, counts 130,050 exact
    ///     triangles and none without a bound, and is Information. Near misses: always the plan world (the entry would
    ///     draw world 1's five variants over test.COL), and a reader lighting an unregistered map under the registry's
    ///     first world (its read would carry variants and a baked row).
    /// </summary>
    [Fact]
    public void ExportWorld_FollowsTheRule()
    {
        var file = Read(Install(), new RedguardSceneModelReader(), ClassicExportLight.GameValue);
        var entry = Read(Install(), RedguardSceneModelReader.ForExport(
            new RedguardSceneTerrainLight(2, "the world of this entry")), ClassicExportLight.GameValue);

        Assert.Equal(World1Variants, TerrainMaterialNames(file));
        var fileRow = file.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, fileRow.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, fileRow.Severity);
        var fileText = Text(fileRow);
        Assert.Contains("in state default (Redguard TEST under WORLD.INI world 1 (the plan world, the first WORLD.INI " +
                        "world that registers TEST", fileText, StringComparison.Ordinal);
        Assert.Contains("), SHADE.000, test.COL: the terrain TEST.WLD as RG.EXE shades the scape", fileText,
            StringComparison.Ordinal);
        Assert.Contains("Dropped: " + RedguardSceneTerrainShading.ExportDropped[0] + ".", fileText,
            StringComparison.Ordinal);
        Assert.Contains("Triangles: 130050 exact, 0 approximated", fileText, StringComparison.Ordinal);
        Assert.Contains(", 0 without a proved bound", fileText, StringComparison.Ordinal);
        Assert.EndsWith("Outcome Exact.", fileText, StringComparison.Ordinal);

        Assert.Equal(World2Variants, TerrainMaterialNames(entry));
        Pixels(entry, "TEXTURE.302#0 row 26", [65, 75, 85, 95],
            XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i))));
        var entryRow = entry.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, entryRow.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, entryRow.Severity);
        Assert.Contains("(Redguard TEST under WORLD.INI world 2 (the world of this entry), SHADE.028, dusk.COL: ",
            Text(entryRow), StringComparison.Ordinal);
        Assert.Contains("Triangles: 130050 exact", Text(entryRow), StringComparison.Ordinal);

        var unregistered = Install();
        unregistered.Files[RedguardSceneTestInstall.RegistryPath] = Encoding.ASCII.GetBytes(OtherMapRegistry);

        // An unregistered map's palette is its same-stem TEST.COL (the plan's fallback), so the palette moves there.
        unregistered.Files["3dart/TEST.COL"] = unregistered.Files[RedguardSceneTestInstall.PalettePath];
        unregistered.Files.Remove(RedguardSceneTestInstall.PalettePath);
        var export = Read(unregistered, new RedguardSceneModelReader(), ClassicExportLight.GameValue);
        var plain = Read(unregistered, new RedguardSceneModelReader(), null);
        var row = export.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        Assert.Equal("The game's light is not applied: no WORLD.INI world registers this map.", Text(row));
        Assert.Equal(Json(ClassicExportLight.WithRow(plain,
            ClassicExportLight.NotAppliedRow(ClassicExportLight.NoWorldReason))), Json(export));
        Assert.DoesNotContain(export.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded);

        // No WORLD.INI at all (a loose map read without its data root): whether a world registers the map is unknown,
        // so the row says WORLD.INI could not be read and why, never that no world registers the map.
        var unread = Install();
        unread.Files.Remove(RedguardSceneTestInstall.RegistryPath);
        unread.Files["3dart/TEST.COL"] = unread.Files[RedguardSceneTestInstall.PalettePath];
        unread.Files.Remove(RedguardSceneTestInstall.PalettePath);
        var unreadExport = Read(unread, new RedguardSceneModelReader(), ClassicExportLight.GameValue);
        var unreadPlain = Read(unread, new RedguardSceneModelReader(), null);
        var unreadRow = unreadExport.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, unreadRow.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, unreadRow.Severity);
        var unreadText = Text(unreadRow);
        Assert.StartsWith("The game's light is not applied: " + ClassicExportLight.NoRegistryReason +
                          " (WORLD.INI is absent: ", unreadText, StringComparison.Ordinal);
        Assert.DoesNotContain(ClassicExportLight.NoWorldReason, unreadText, StringComparison.Ordinal);
        Assert.Equal(Json(ClassicExportLight.WithRow(unreadPlain, unreadRow)), Json(unreadExport));
    }

    /// <summary>
    ///     The gate is widened for an export request only: the world view's terrain light (the internal constructor, not
    ///     marked as an export) is still refused on a conversion, with or without the light option, and on an inspection,
    ///     with the same error and parameter; an export world carrying a palette light publisher is refused when the reader
    ///     is made. Near miss: a gate that admits any terrain light on a conversion (the first read would return).
    /// </summary>
    [Fact]
    public void ConversionWithoutExportRequest_StillRefused()
    {
        var light = new RedguardSceneTerrainLight(1, "day");

        foreach (var (option, purpose) in new (string?, ModelReadPurpose)[]
                 {
                     (ClassicExportLight.GameValue, ModelReadPurpose.Conversion), (null, ModelReadPurpose.Conversion),
                     (ClassicExportLight.GameValue, ModelReadPurpose.Inspection)
                 })
        {
            var error = Assert.Throws<ArgumentException>(() =>
                Read(Install(), new RedguardSceneModelReader(XnGineTextureCodec.Instance, light), option, purpose));
            Assert.Equal("context", error.ParamName);
            Assert.StartsWith(PreviewOnlyError, error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>(() => RedguardSceneModelReader.ForExport(
            light with { PublishPaletteLight = static _ => { } }));
        var export = Read(Install(), RedguardSceneModelReader.ForExport(light), ClassicExportLight.GameValue);
        Assert.Equal(ClassicExportLight.BakedCode, export.Diagnostics[0].Code);
    }

    /// <summary>
    ///     <c>--light none</c>, a read without the option and an inspection are exactly the read before the export light:
    ///     the same document JSON byte for byte after normalizing the private mesh owner's per-read GUID, the raw terrain
    ///     materials (lit, one per record) and no light row; an export reader without <c>game</c> is the registered reader's
    ///     read; an unknown value is refused. Near misses: lighting on <c>none</c> or on an inspection, a row added by the reader, an export reader
    ///     that lights without the option.
    /// </summary>
    [Fact]
    public void LightNone_NoOptionAndInspection_AreTodaysRead()
    {
        var absent = Read(Install(), new RedguardSceneModelReader(), null);
        var none = Read(Install(), new RedguardSceneModelReader(), ClassicExportLight.NoneValue);
        var entryNone = Read(Install(), RedguardSceneModelReader.ForExport(new RedguardSceneTerrainLight(2, "dusk")),
            ClassicExportLight.NoneValue);
        var entryAbsent = Read(Install(), RedguardSceneModelReader.ForExport(new RedguardSceneTerrainLight(2, "dusk")),
            null);
        var inspectedAbsent = Read(Install(), new RedguardSceneModelReader(), null, ModelReadPurpose.Inspection);
        var inspected = Read(Install(), new RedguardSceneModelReader(), ClassicExportLight.GameValue,
            ModelReadPurpose.Inspection);

        var expected = Json(absent);
        Assert.Equal(expected, Json(none));
        Assert.Equal(expected, Json(entryNone));
        Assert.Equal(expected, Json(entryAbsent));
        Assert.Equal(Json(inspectedAbsent), Json(inspected));
        Assert.Equal(RawTerrainMaterials, TerrainMaterialNames(none));
        Assert.All(TerrainMaterials(none), static material => Assert.False(material.Unlit, material.Name));
        foreach (var document in new[] { none, inspected })
        {
            Assert.DoesNotContain(document.Diagnostics, static diagnostic =>
                diagnostic.Code is ClassicExportLight.BakedCode or ClassicExportLight.NotAppliedCode);
        }

        Assert.Throws<ArgumentException>(() => Read(Install(), new RedguardSceneModelReader(), "bright"));
    }

    /// <summary>
    ///     The export's variants sample Nearest (wrap kept, no anisotropy) while each variant's image is the world view's
    ///     byte for byte; the world view's read keeps its automatic sampler, and a world view read given the light option
    ///     is the same document as without it (the world view's reader never reads the option). Near misses: Nearest
    ///     written into the shading every read shares (the world view's sampler would change), none on the export, or a
    ///     variant image the export rebuilds differently.
    /// </summary>
    [Fact]
    public void ExportSamplesNearest_WhileTheWorldViewKeepsItsDocument()
    {
        var light = new RedguardSceneTerrainLight(1, "day");
        var export = Read(Install(), RedguardSceneModelReader.ForExport(light), ClassicExportLight.GameValue);
        var view = Read(Install(), new RedguardSceneModelReader(XnGineTextureCodec.Instance, light), null,
            ModelReadPurpose.Preview);
        var viewWithOption = Read(Install(), new RedguardSceneModelReader(XnGineTextureCodec.Instance, light),
            ClassicExportLight.GameValue, ModelReadPurpose.Preview);

        Assert.Equal(World1Variants, TerrainMaterialNames(export));
        Assert.Equal(World1Variants, TerrainMaterialNames(view));
        foreach (var material in TerrainMaterials(export))
        {
            var binding = material.Texture!.Value;
            Assert.Equal(NearestRepeat, export.Samplers[binding.SamplerIndex]);
            Assert.Null(export.Samplers[binding.SamplerIndex].Anisotropy);
            var twin = Assert.Single(TerrainMaterials(view), candidate => candidate.Name == material.Name);
            Assert.Equal(AutomaticRepeat, view.Samplers[twin.Texture!.Value.SamplerIndex]);
            Assert.Equal(view.Images[twin.Texture!.Value.ImageIndex].CopyContent(),
                export.Images[binding.ImageIndex].CopyContent());
            Assert.True(material.Unlit, material.Name);
        }

        Assert.Equal(Json(view), Json(viewWithOption));
        Assert.DoesNotContain(view.Diagnostics, static diagnostic =>
            diagnostic.Code is ClassicExportLight.BakedCode or ClassicExportLight.NotAppliedCode);
    }

    /// <summary>The install of <see cref="RedguardSceneTerrainShadingTests" /> (see the type summary).</summary>
    private static RedguardSceneTestInstall Install()
    {
        var install = RedguardSceneTestInstall.Standard(terrain: true);
        install.Files[RedguardSceneTestInstall.RegistryPath] = Encoding.ASCII.GetBytes(Registry);
        install.Files[RedguardSceneTestInstall.TerrainPath] = RedguardWorldTestData.Wld(
            static (x, z) => (x, z) is (11, 21) ? (byte)10 : (byte)0,
            static (x, z) => (x, z) is (3, 5) ? (byte)1 : (byte)0);
        install.Files["3dart/TEXTURE.302"] = XnGineTestTextureBuilder.TextureFile("Landscape",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[10, 20, 30, 40]]),
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[50, 60, 70, 80]])).Bytes;
        install.Files["3dart/SHADE.000"] =
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + row + 1) & 0xFF));
        install.Files["3dart/SHADE.028"] =
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + 2 * row + 3) & 0xFF));
        install.Files["3dart/dusk.COL"] = XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i))));
        return install;
    }

    /// <summary>
    ///     Reads the install's map through a given reader with Shared's within-source resolver, the light option (or none)
    ///     and a purpose, then validates the document's structure.
    /// </summary>
    private static ModelDocument Read(RedguardSceneTestInstall install, RedguardSceneModelReader reader, string? light,
        ModelReadPurpose purpose = ModelReadPurpose.Conversion)
    {
        var source = new InMemoryAssetSource("redguard-light-option");
        foreach (var (path, bytes) in install.Files)
        {
            if (!string.Equals(path, RedguardSceneTestInstall.MapPath, StringComparison.Ordinal))
            {
                source.Add(path, bytes);
            }
        }

        var map = install.Files[RedguardSceneTestInstall.MapPath];
        var item = new ModelSourceItem(source, source.Add(RedguardSceneTestInstall.MapPath, map));
        var options = light is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { [ClassicExportLight.AppOption] = light };
        using var input = new MemoryStream(map, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, options, null, purpose);
            var document = reader.Read(item, context, Token).Document;
            SceneValidation.ValidateStructure(document, Token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The terrain's primitives: the mesh of the node under the <c>terrain</c> placement's helper root.</summary>
    private static IReadOnlyList<ScenePrimitive> Terrain(ModelDocument document)
    {
        var helper = Assert.Single(document.Nodes, static node => node.Name == "terrain");
        return document.Meshes[document.Nodes[Assert.Single(helper.Children)].MeshIndex!.Value].Primitives;
    }

    /// <summary>The distinct materials the terrain's primitives draw.</summary>
    private static List<SceneMaterial> TerrainMaterials(ModelDocument document)
    {
        return Terrain(document).Select(primitive => document.Materials[primitive.MaterialIndex!.Value]).Distinct()
            .ToList();
    }

    /// <summary>The distinct terrain material names, ordered ordinally.</summary>
    private static string[] TerrainMaterialNames(ModelDocument document)
    {
        return TerrainMaterials(document).Select(static material => material.Name).Distinct()
            .Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Every triangle, as its three positions in drawn order, of the terrain primitives drawing one material.</summary>
    private static List<Vector3[]> Triangles(ModelDocument document, string material)
    {
        var triangles = new List<Vector3[]>();
        foreach (var primitive in Terrain(document).Where(candidate =>
                     document.Materials[candidate.MaterialIndex!.Value].Name == material))
        {
            for (var k = 0; k < primitive.Indices.Count; k += 3)
            {
                triangles.Add([
                    primitive.Vertices[primitive.Indices[k]].Position,
                    primitive.Vertices[primitive.Indices[k + 1]].Position,
                    primitive.Vertices[primitive.Indices[k + 2]].Position
                ]);
            }
        }

        return triangles;
    }

    /// <summary>A terrain variant's image is an indexed PNG of exactly these indices over exactly this palette.</summary>
    private static void Pixels(ModelDocument document, string name, byte[] indices, byte[] rgb)
    {
        var material = Assert.Single(TerrainMaterials(document), candidate => candidate.Name == name);
        var png = document.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(indices, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
    }

    /// <summary>A diagnostic's raw message, resolved through Shared's catalog.</summary>
    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>Compares every dump byte except the private mesh owner's per-read random identifier.</summary>
    /// <param name="document">The complete read, including native metadata, source paths and payloads.</param>
    /// <returns>The exact dump with only its one private source's GUID replaced by a fixed token.</returns>
    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        var json = output.ToArray();
        // Composition stores AssetReference.ToString(), while native source locations and their asset references
        // retain the bare SourceId. Normalize the same private owner in every form, keeping all surrounding bytes.
        ReadOnlySpan<byte> prefix = "bmt-redguard-scene-meshes-"u8;
        byte[]? owner = null;
        var cursor = 0;
        while (json.AsSpan(cursor).IndexOf(prefix) is var found && found >= 0)
        {
            var start = cursor + found + prefix.Length;
            Assert.True(start + 32 <= json.Length);
            var identity = json.AsSpan(start, 32);
            Assert.True(Guid.TryParseExact(Encoding.ASCII.GetString(identity), "N", out _));
            var suffix = json.AsSpan(start + 32);
            Assert.True(suffix.StartsWith(", Path = "u8) || suffix.StartsWith("\""u8) ||
                        suffix.StartsWith(":"u8), "The private GUID must end at its source-identity boundary.");
            if (owner is null) owner = identity.ToArray();
            else Assert.True(identity.SequenceEqual(owner), "One scene read must retain one private mesh source owner.");
            identity.Fill((byte)'0');
            cursor = start + 32;
        }

        Assert.NotNull(owner);
        return json;
    }
}
