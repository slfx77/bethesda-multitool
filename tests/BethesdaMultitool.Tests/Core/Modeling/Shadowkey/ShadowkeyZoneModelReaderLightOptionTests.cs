using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The zone reader's export light choice (LIT-EXPORT design 2026-11-11, stage 1): the zone document already is the
///     game's static light (each triangle through its <c>.zlu</c> row at zero view distance), so <c>game</c> and no option
///     are the same read, and <c>none</c> writes each texture's base image (its indices through the zone's <c>.pal</c>)
///     and no light-row variant. The default document itself is pinned by
///     <see cref="ShadowkeyZoneModelReaderTests" /> (the oracle's terrain and variant digests, five images, one material
///     per variant) and, on retail, by the Bucket-B <c>ShadowkeyZoneTexturesRetailTests</c>; these cases read through the
///     same path without the option.
/// </summary>
public class ShadowkeyZoneModelReaderLightOptionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     <c>none</c> on the builder zone whose surfaces 0 and 2 draw texture 1 and surface 1 texture 0 (every triangle at
    ///     row 4, so the lit read holds the variants <c>ztx01@r04</c> and <c>ztx00@r04</c>, in that first-use order): the
    ///     unlit document holds the two base images and the sky, no light-row image; its terrain materials are
    ///     <c>testzone.ztx01</c> and <c>testzone.ztx00</c>, each bound to its texture's base image, whose PLTE is the zone's
    ///     <c>.pal</c>; every primitive keeps its name, vertices and triangles and binds its variant's texture; the terrain
    ///     row lists no variant and names the reason and the textures [1, 0]; the light diagnostics say the terrain is
    ///     unlit.
    /// </summary>
    [Fact]
    public void LightNone_WritesBaseImages()
    {
        var files = new ShadowkeyTestBuilder.Zone { SurfaceTextures = [1, 0, 1] }.Build();

        var lit = ReadZone(files).Document;
        var unlit = ReadZone(files, options: Light(ClassicExportLight.NoneValue)).Document;

        SceneValidation.ValidateStructure(unlit, Token);
        // Control: the default read draws the two textures through their row-4 variants (five images with the sky).
        Assert.Equal(2, lit.Images.Count(static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer));
        Assert.Equal(5, lit.Images.Count);
        Assert.DoesNotContain(unlit.Images, static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);
        Assert.Equal(3, unlit.Images.Count);
        var textures = Enumerable.Range(0, unlit.Images.Count)
            .Where(i => unlit.Images[i].Source?.Container == ShadowkeyModelImages.TextureContainer).ToList();
        Assert.Equal(2, textures.Count);

        var terrain = unlit.Materials.Take(2).ToList();
        Assert.EndsWith("testzone.ztx01", terrain[0].Name, StringComparison.Ordinal);
        Assert.EndsWith("testzone.ztx00", terrain[1].Name, StringComparison.Ordinal);
        foreach (var (material, texture) in terrain.Zip(new[] { 1, 0 }))
        {
            var binding = material.Texture!.Value;
            Assert.Equal(textures[texture], binding.ImageIndex);
            var image = unlit.Images[binding.ImageIndex];
            Assert.Equal(material.Name, image.Name);
            Assert.Equal((SceneAlphaMode.Opaque, true, false), (material.AlphaMode, material.Unlit, material.DoubleSided));
            // The base image's colors are the .pal's (the default palette: entry 3 is (3, 252, 1)), not a .zlu row's.
            Assert.Equal(ShadowkeyTestBuilder.Zone.DefaultPalette(), StandardPng(image).Palette);
        }

        Assert.Equal(lit.Materials.Count, unlit.Materials.Count);
        Assert.Equal(lit.Meshes.Count, unlit.Meshes.Count);
        var terrainPrimitives = 0;
        for (var m = 0; m < lit.Meshes.Count; m++)
        {
            var before = lit.Meshes[m].Primitives;
            var after = unlit.Meshes[m].Primitives;
            Assert.Equal(before.Count, after.Count);
            for (var p = 0; p < before.Count; p++)
            {
                Assert.Equal(before[p].Name, after[p].Name);
                Assert.Equal(before[p].Indices, after[p].Indices);
                Assert.Equal(Float32Digest(Positions(before[p])), Float32Digest(Positions(after[p])));
                Assert.Equal(Float32Digest(TexCoords(before[p])), Float32Digest(TexCoords(after[p])));
                if (before[p].MaterialIndex is not { } litMaterial)
                {
                    Assert.Null(after[p].MaterialIndex);
                    continue;
                }

                // A variant material <stem>.ztxNN@rRR becomes <stem>.ztxNN; the sky's material stays as it was.
                var litName = lit.Materials[litMaterial].Name;
                var row = litName.LastIndexOf("@r", StringComparison.Ordinal);
                Assert.Equal(row < 0 ? litName : litName[..row], unlit.Materials[after[p].MaterialIndex!.Value].Name);
                terrainPrimitives += row < 0 ? 0 : 1;
            }
        }

        Assert.NotEqual(0, terrainPrimitives);

        var litRow = TerrainRow(lit);
        var unlitRow = TerrainRow(unlit);
        Assert.Equal(2, litRow["variants"]!.AsArray().Count);
        Assert.Null(unlitRow["variants"]);
        Assert.Null(unlitRow["variantFields"]);
        Assert.Equal(ClassicExportLight.UnlitExportReason, unlitRow["unlitExport"]!["reason"]!.GetValue<string>());
        Assert.Equal(new[] { 1, 0 },
            unlitRow["unlitExport"]!["textures"]!.AsArray().Select(static n => n!.GetValue<int>()));
        Assert.Equal(litRow["kept"]!.GetValue<int>(), unlitRow["kept"]!.GetValue<int>());

        Assert.Contains(lit.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.LightPerTriangle);
        Assert.DoesNotContain(unlit.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.LightPerTriangle);
        var view = Text(Assert.Single(unlit.Diagnostics,
            static d => d.Code == ShadowkeyModelDiagnostics.ViewTermsNotDrawn));
        Assert.StartsWith("the terrain is the unlit export (unlit export requested): each triangle shows its texture's " +
                          "base image, the indices through the zone's .pal", view, StringComparison.Ordinal);
        Assert.EndsWith("; 2 (texture, row) variants are not built", view, StringComparison.Ordinal);
        // The not-applied light row is the workflow's (S1's contract), never the reader's.
        Assert.DoesNotContain(unlit.Diagnostics, static d => d.Code == ClassicExportLight.NotAppliedCode);
    }

    /// <summary>
    ///     One unlit material per drawn texture, whatever rows its triangles take: the builder zone of
    ///     <see cref="LightNone_WritesBaseImages" /> with interior cell (2, 2) given k = 1 (flags 0x10) and a second
    ///     prototype whose underside is surface 2 (texture 1). Every corner light is 0, clamped to 0x400, so texture 1
    ///     draws at rows 4 and 5 (cell (2, 2), the last interior cell) and texture 0 at row 4 only: the lit read holds three
    ///     light-row variants (ztx01@r04, ztx00@r04, ztx01@r05). <c>none</c> holds two terrain materials, and the
    ///     primitives of both texture-1 variants bind the same one, <c>testzone.ztx01</c>. Near miss: one unlit material per
    ///     (texture, row) variant bound to its base image (three terrain materials), which a fixture with one row per
    ///     texture cannot tell from the designed rule.
    /// </summary>
    [Fact]
    public void LightNone_BindsOneMaterialPerTexture_AcrossRows()
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[2 * 4 + 2] = ((byte)0x10, (ushort)1);
        var files = new ShadowkeyTestBuilder.Zone
        {
            SurfaceTextures = [1, 0, 1],
            Cells = cells,
            Prototypes =
                [ShadowkeyTestBuilder.Prototype.Flat, ShadowkeyTestBuilder.Prototype.Flat with { Underside = 2 }]
        }.Build();

        var lit = ReadZone(files).Document;
        var unlit = ReadZone(files, options: Light(ClassicExportLight.NoneValue)).Document;

        SceneValidation.ValidateStructure(unlit, Token);
        // Control: texture 1 draws at two rows and texture 0 at one, so the lit read holds three variants.
        Assert.Equal(3, lit.Images.Count(static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer));
        Assert.Equal(3, TerrainRow(lit)["variants"]!.AsArray().Count);
        Assert.Equal(new[] { 1, 0 },
            TerrainRow(unlit)["unlitExport"]!["textures"]!.AsArray().Select(static n => n!.GetValue<int>()));

        var terrainMaterials = new HashSet<int>();
        var textureOneMaterials = new HashSet<int>();
        var textureOneRows = new HashSet<string>(StringComparer.Ordinal);
        Assert.Equal(lit.Meshes.Count, unlit.Meshes.Count);
        for (var m = 0; m < lit.Meshes.Count; m++)
        {
            var before = lit.Meshes[m].Primitives;
            var after = unlit.Meshes[m].Primitives;
            Assert.Equal(before.Count, after.Count);
            for (var p = 0; p < before.Count; p++)
            {
                if (before[p].MaterialIndex is not { } litMaterial)
                {
                    continue;
                }

                var litName = lit.Materials[litMaterial].Name;
                var row = litName.LastIndexOf("@r", StringComparison.Ordinal);
                if (row < 0)
                {
                    continue;
                }

                var unlitMaterial = after[p].MaterialIndex!.Value;
                terrainMaterials.Add(unlitMaterial);
                if (litName[..row].EndsWith("testzone.ztx01", StringComparison.Ordinal))
                {
                    textureOneMaterials.Add(unlitMaterial);
                    textureOneRows.Add(litName[row..]);
                }
            }
        }

        Assert.Equal(2, terrainMaterials.Count);
        Assert.Equal(new[] { "@r04", "@r05" }, textureOneRows.Order(StringComparer.Ordinal));
        var shared = Assert.Single(textureOneMaterials);
        Assert.EndsWith("testzone.ztx01", unlit.Materials[shared].Name, StringComparison.Ordinal);
        Assert.Equal(lit.Materials.Count - 1, unlit.Materials.Count);
    }

    /// <summary>
    ///     <c>game</c> (any case) is the read without the option, byte for byte as the document JSON states it, with its
    ///     two light-row variants; a value other than <c>game</c> or <c>none</c> is refused before the zone is read.
    /// </summary>
    [Fact]
    public void Game_IsTheReadWithoutTheOption_AndAnotherValueIsRefused()
    {
        var files = new ShadowkeyTestBuilder.Zone().Build();

        var absent = ReadZone(files).Document;
        var game = ReadZone(files, options: Light(ClassicExportLight.GameValue)).Document;
        var shouted = ReadZone(files, options: Light("GAME")).Document;
        var none = ReadZone(files, options: Light(ClassicExportLight.NoneValue)).Document;

        var expected = Json(absent);
        Assert.Equal(expected, Json(game));
        Assert.Equal(expected, Json(shouted));
        Assert.Equal(2, game.Images.Count(static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer));
        // Control: the option reaches the reader (none changes the document), so the equality above is not vacuous.
        Assert.NotEqual(expected, Json(none));

        var error = Assert.Throws<ArgumentException>(() => ReadZone(files, options: Light("bright")));
        Assert.Equal("appOptions", error.ParamName);
        Assert.Contains("'bright'", error.Message, StringComparison.Ordinal);
    }

    private static IReadOnlyDictionary<string, string> Light(string value)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal) { [ClassicExportLight.AppOption] = value };
    }

    private static JsonNode TerrainRow(ModelDocument document)
    {
        return JsonNode.Parse(document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind).PayloadJson)!;
    }

    /// <summary>A diagnostic's raw message, resolved through Shared's catalog.</summary>
    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        return output.ToArray();
    }
}
