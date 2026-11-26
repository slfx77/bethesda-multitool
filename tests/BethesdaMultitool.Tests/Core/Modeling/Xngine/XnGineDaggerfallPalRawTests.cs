using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Xngine.XnGineTextureTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     DF1995-TEXTURES T3 (the model readers' texture sources): the XnGine model reader (<see cref="XnGineModelTextures" />,
///     <c>mesh info</c>, <c>mesh convert</c>, every Daggerfall scene's meshes) and the scene flats
///     (<see cref="DaggerfallSceneFlats" />) draw a Daggerfall read through ART_PAL.COL when the source answers it, and
///     only when it answers no ART_PAL.COL at all through PAL.RAW (<see cref="DaggerfallTexturePalette" />), so a block
///     scene's models and flats agree with the mesh pane. Near miss, the base: with no ART_PAL.COL every textured key and
///     every flat was untextured, PAL.RAW beside it or not, and the reason named ART_PAL.COL alone.
/// </summary>
/// <remarks>
///     Companions from <see cref="XnGineTestTextureBuilder" /> (no code shared with the readers), read back independently
///     (the PNG's PLTE and indices from its chunks, bit replication and the sRGB transfer function restated in
///     <see cref="XnGineTextureTestSupport" />). PAL.RAW's entry i is (i &amp; 63, 5i &amp; 63, 63 - (i &amp; 63)).
/// </remarks>
public sealed class XnGineDaggerfallPalRawTests
{
    private static readonly byte[] PalRaw =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)(i & 63), (byte)((i * 5) & 63), (byte)(63 - (i & 63))));

    private static readonly byte[] ArtPalette =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    private static readonly byte[] SingleFrame = [1, 2, 3, 63, 250, 251, 252, 253];

    /// <summary>
    ///     No ART_PAL.COL, a PAL.RAW: the document's one palette is PAL.RAW, typed Vga6 in the RAW container with the file
    ///     as its original, every entry bit-replicated and opaque, by the assumed PAL.RAW rule; TEXTURE.042 record 0 binds
    ///     an indexed PNG whose PLTE is that palette; the solid key (set 000, record 5) takes entry 5 as its linear base
    ///     color; the texture row's palette selection names the DAC start palette, Assumed; and the choice raises the
    ///     palette-assumed diagnostic naming PAL.RAW. Near miss, the base: no palette, both keys missing.
    /// </summary>
    [Fact]
    public void ModelReader_WithoutArtPalCol_DrawsThroughPalRaw()
    {
        var document = Read(DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0), XnGineTestTextureBuilder.Key(0, 5)),
            Companions(("PAL.RAW", PalRaw)), XnGineModelTestSupport.Game("daggerfall")).Document;

        var palette = Assert.Single(document.Palettes);
        Assert.Equal((DaggerfallTexturePalette.RawFileName, ScenePaletteEncoding.Vga6, XnGineModelPalettes.PalRawContainer),
            (palette.Name, palette.Encoding, palette.Container));
        Assert.Equal(PalRaw, palette.OriginalContent.ToArray());
        for (var i = 0; i < 256; i++)
        {
            Assert.Equal(new ScenePaletteEntry(Expand6(PalRaw[i * 3]), Expand6(PalRaw[i * 3 + 1]),
                Expand6(PalRaw[i * 3 + 2]), 255), palette.Entries[i]);
        }

        Assert.Equal((XnGineModelPalettes.PalRawRuleId, SceneValueProvenance.Assumed),
            (palette.ExpansionRule.Id, palette.ExpansionRule.Provenance));
        Assert.Equal(XnGineModelPalettes.OpaqueRuleId, palette.TransparencyRule!.Id);
        Assert.Empty(palette.TransparentIndices);

        var image = Assert.Single(document.Images);
        Assert.Equal("TEXTURE.042#0", image.Name);
        var source = image.Source!;
        Assert.Equal(0, source.PaletteIndex);
        var png = source.StandardPayload!.Payload.CopyContent();
        Assert.Equal(SingleFrame, Indices(png));
        Assert.Equal(Widened(PalRaw), Plte(png));
        Assert.Equal(new Vector4(Linear(Expand6(PalRaw[15])), Linear(Expand6(PalRaw[16])), Linear(Expand6(PalRaw[17])), 1f),
            document.Materials[1].BaseColor);

        var row = JsonNode.Parse(Assert.Single(XnGineModelTestSupport.Rows(document, XnGineModelTextures.TextureKind))
            .PayloadJson)!;
        Assert.Equal("Daggerfall DAC start palette", row["paletteSelection"]!["rule"]!.GetValue<string>());
        Assert.Equal(nameof(SceneValueProvenance.Assumed), row["paletteSelection"]!["provenance"]!.GetValue<string>());
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing);
        Assert.Contains(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed &&
                                                          Text(d).Contains("PAL.RAW", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Control: ART_PAL.COL and PAL.RAW together: ART_PAL.COL is the one palette, as before (Rgb8, the COL rule,
    ///     reverse engineered), and no palette-assumed diagnostic is raised, so every build that ships ART_PAL.COL reads
    ///     exactly as before.
    /// </summary>
    [Fact]
    public void ModelReader_ArtPalColWinsWhenPresent()
    {
        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        var document = Read(DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0)),
            Companions(("PAL.RAW", PalRaw), ("ART_PAL.COL", col)), XnGineModelTestSupport.Game("daggerfall")).Document;

        var palette = Assert.Single(document.Palettes);
        Assert.Equal((XnGineModelPalettes.ColContainer, XnGineModelPalettes.ColRuleId), (palette.Container,
            palette.ExpansionRule.Id));
        Assert.Equal(col, palette.OriginalContent.ToArray());
        Assert.Equal(ArtPalette, Plte(Assert.Single(document.Images).Source!.StandardPayload!.Payload.CopyContent()));
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed);
    }

    /// <summary>
    ///     Neither palette (a PAL.PAL alone, which is never read): no palette, the textured key is missing, and its reason
    ///     names both ART_PAL.COL and PAL.RAW (near miss, the base: ART_PAL.COL alone). Control: a Redguard read beside the
    ///     same PAL.RAW never takes it (Redguard's own rule, unchanged): it has no palette, and its missing key's reason is
    ///     Redguard's default art_pal.col, never PAL.RAW, so the control fails if the read is not Redguard's or if PAL.RAW
    ///     reaches it; its twin with art_pal.col beside it draws that COL palette, so the read does reach the palette step.
    /// </summary>
    [Fact]
    public void ModelReader_NeitherPalette_NamesBoth_AndRedguardNeverTakesPalRaw()
    {
        var mesh = DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0));
        var document = Read(mesh, Companions(("PAL.PAL", XnGineTestTextureBuilder.ColFile(ArtPalette))),
            XnGineModelTestSupport.Game("daggerfall")).Document;

        Assert.Empty(document.Palettes);
        Assert.Empty(document.Images);
        var missing = Text(Assert.Single(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing));
        Assert.Contains("ART_PAL.COL", missing, StringComparison.Ordinal);
        Assert.Contains("PAL.RAW", missing, StringComparison.Ordinal);
        Assert.DoesNotContain("PAL.PAL", missing, StringComparison.Ordinal);

        // Header +20 = 1714 makes the record Redguard's by content, as the Redguard texture tests read one.
        var redguardMesh = Mesh(8, 1714, XnGineTestTextureBuilder.Key(42, 0));
        var redguard = Read(redguardMesh, Companions(("PAL.RAW", PalRaw))).Document;
        Assert.Empty(redguard.Palettes);
        Assert.Empty(redguard.Images);
        var redguardMissing =
            Text(Assert.Single(redguard.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing));
        Assert.Contains("the Redguard default palette art_pal.col is unavailable", redguardMissing,
            StringComparison.Ordinal);
        Assert.DoesNotContain("PAL.RAW", redguardMissing, StringComparison.Ordinal);

        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        var redguardCol = Read(redguardMesh, Companions(("PAL.RAW", PalRaw), ("art_pal.col", col))).Document;
        Assert.Equal(col, Assert.Single(redguardCol.Palettes).OriginalContent.ToArray());
    }

    /// <summary>
    ///     The scene flats agree: an RDB block whose companions hold PAL.RAW and no ART_PAL.COL places a TEXTURE.210 flat
    ///     whose PNG's PLTE is PAL.RAW widened with index 0 transparent (the flats' rule), and its mesh's TEXTURE.002 image
    ///     takes the same PLTE with no transparency; no sprite is untextured. Near miss, the base: the flat is untextured
    ///     (<see cref="DaggerfallSceneDiagnostics.SpriteUntextured" />) and the mesh has no image. Control: with ART_PAL.COL
    ///     beside it as well, the flat's PLTE is ART_PAL.COL's.
    /// </summary>
    [Fact]
    public void SceneFlats_WithoutArtPalCol_DrawThroughPalRaw_AsTheMeshesDo()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.OtherMeshName);
        builder.AddFlat(0, (0, 0, 0), 210, 0);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var block = builder.Build();
        var companions = DaggerfallSceneTestSupport.Companions();
        Assert.True(companions.Remove("ART_PAL.COL"));
        companions["PAL.RAW"] = PalRaw;

        var converted = DaggerfallSceneTestSupport.ReadBlock(block, companions, ModelReadPurpose.Conversion,
            cancellationToken: TestContext.Current.CancellationToken).Document;

        Assert.DoesNotContain(converted.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.SpriteUntextured);
        var flatPng = Assert.Single(converted.Images, static image => image.Name == "TEXTURE.210#0")
            .Source!.StandardPayload!.Payload.CopyContent();
        Assert.Equal(Widened(PalRaw), Plte(flatPng));
        Assert.True(HasTransparency(flatPng));
        var meshPng = Assert.Single(converted.Images, static image => image.Name != "TEXTURE.210#0")
            .Source!.StandardPayload!.Payload.CopyContent();
        Assert.Equal(Widened(PalRaw), Plte(meshPng));
        Assert.False(HasTransparency(meshPng));

        var withCol = DaggerfallSceneTestSupport.Companions();
        withCol["PAL.RAW"] = PalRaw;
        var retail = DaggerfallSceneTestSupport.ReadBlock(block, withCol, ModelReadPurpose.Conversion,
            cancellationToken: TestContext.Current.CancellationToken).Document;
        var retailFlat = Assert.Single(retail.Images, static image => image.Name == "TEXTURE.210#0")
            .Source!.StandardPayload!.Payload.CopyContent();
        Assert.Equal(DaggerfallSceneTestSupport.Palette()[8..], Plte(retailFlat));
    }

    /// <summary>TEXTURE.042 (record 0 single-frame 4 x 2, <see cref="SingleFrame" />) and the given palette files.</summary>
    private static Dictionary<string, byte[]> Companions(params (string Name, byte[] Bytes)[] palettes)
    {
        var companions = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["TEXTURE.042"] = XnGineTestTextureBuilder.TextureFile("Test Set",
                new XnGineTestTextureBuilder.TextureRecord(4, 2, [SingleFrame])).Bytes
        };
        foreach (var (name, bytes) in palettes)
        {
            companions[name] = bytes;
        }

        return companions;
    }

    /// <summary>A 6-bit palette's 768 components widened by the restated bit replication: the PLTE a PNG of it holds.</summary>
    private static byte[] Widened(byte[] rgb768)
    {
        return rgb768.Select(Expand6).ToArray();
    }

    /// <summary>A diagnostic's message resolved through Shared's string catalog.</summary>
    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
