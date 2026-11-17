using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Xngine.XnGineTextureTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     Textures and typed palettes of the XnGine readers (cut-1c plan section 8, slice 7; section 5) on synthetic companions
///     written by <see cref="XnGineTestTextureBuilder" />: per game, the image a key resolves to (Original, the indexed PNG
///     and its PLTE, the palette binding), the solid colors (with the N versus 128 + N control), the frame-0 derivations
///     (with a StandardPayload control), the D9 inspection spy (with the conversion path as its control), the palette
///     entries against an independent expansion of the original bytes (one entry changed as the control), the two
///     Battlespire palettes swapped as the paletteIndex control, the out-of-range palette index, the Blender package
///     revision (a palette-targeted native row as the control), the Redguard palette rule and the scoped by-name refusal.
/// </summary>
public sealed class XnGineModelTexturesTests : IDisposable
{
    private static readonly byte[] ArtPalette = XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    /// <summary>The tables a BSI palette keeps beside its HICL entries: the CMAP and the HTBL light ramp.</summary>
    private static readonly string[] BsiAuxiliaryTables = ["CMAP", "HTBL"];

    private static readonly byte[] SingleFrame = [0, 1, 2, 3, 250, 251, 252, 253];

    private static readonly byte[] FrameA = [5, 6, 7, 8, 9, 10];

    private static readonly byte[] FrameB = [11, 12, 13, 14, 15, 16];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-xngine-textures-" + Guid.NewGuid().ToString("N"));

    public XnGineModelTexturesTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Daggerfall_TexturedKey_BindsAnIndexedPngOfTheRecord_ThroughArtPal()
    {
        var (texture, ranges) = Texture042();
        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        // A Daggerfall-sized tile: on the 256-unit square the textured key's gradient wraps to 0 in FALL.EXE's rule
        // (DF-PLANE-UV), which would leave the UV scale check below nothing non-zero to compare.
        var mesh = DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0), XnGineTestTextureBuilder.Key(1, 5));
        var document = Read(mesh, Companions(texture, col), XnGineModelTestSupport.Game("daggerfall")).Document;

        var palette = Assert.Single(document.Palettes);
        Assert.Equal(ScenePaletteEncoding.Rgb8, palette.Encoding);
        Assert.Equal(XnGineModelPalettes.ColContainer, palette.Container);
        Assert.Equal(col, palette.OriginalContent.ToArray());
        Assert.Equal(256, palette.Entries.Count);
        for (var i = 0; i < 256; i++)
        {
            Assert.Equal(new ScenePaletteEntry((byte)i, (byte)(255 - i), (byte)(i * 7), 255), palette.Entries[i]);
        }

        Assert.Equal((XnGineModelPalettes.ColRuleId, SceneValueProvenance.ReverseEngineered),
            (palette.ExpansionRule.Id, palette.ExpansionRule.Provenance));
        Assert.Equal(XnGineModelPalettes.OpaqueRuleId, palette.TransparencyRule!.Id);
        Assert.Empty(palette.TransparentIndices);
        Assert.Empty(palette.AuxiliaryTables);

        var image = Assert.Single(document.Images);
        Assert.Equal("TEXTURE.042#0", image.Name);
        var source = image.Source!;
        Assert.Equal(XnGineModelTextures.TextureContainer, source.Container);
        Assert.Equal(texture[ranges[0].Start..ranges[0].End], source.Original!.Content.ToArray());
        Assert.Equal((ranges[0].Start, ranges[0].End - ranges[0].Start), (source.Location!.ByteOffset, source.Location.ByteLength));
        Assert.Equal((4, 2, SceneTextureChannels.Indexed, 8d),
            (source.Descriptor.Width, source.Descriptor.Height, source.Descriptor.Channels, source.Descriptor.BitsPerPixel));
        Assert.Equal(0, source.PaletteIndex);
        Assert.Null(source.Derivation);
        Assert.Equal(SceneImageOrigin.SourceReference, source.Origin);

        var standard = source.StandardPayload!;
        Assert.Equal("png", standard.Payload.Container);
        Assert.Equal("indices unchanged; palette expanded by " + XnGineModelPalettes.ColRuleId, standard.Note);
        var png = standard.Payload.CopyContent();
        Assert.Equal(SingleFrame, Indices(png));
        Assert.Equal(Rgb(palette), Plte(png));
        Assert.False(HasTransparency(png));
        var rgba = PngImageDecoder.Decode(png).Pixels;
        for (var i = 0; i < SingleFrame.Length; i++)
        {
            Assert.Equal(new[] { ArtPalette[SingleFrame[i] * 3], ArtPalette[SingleFrame[i] * 3 + 1], ArtPalette[SingleFrame[i] * 3 + 2], (byte)255 },
                rgba[(i * 4)..(i * 4 + 4)]);
        }

        Assert.Equal(new[] { "TEXTURE.042#0", "TEXTURE.001#5" }, document.Materials.Select(static m => m.Name).ToArray());
        Assert.Equal(new SceneTextureBinding(0, 0), document.Materials[0].Texture);
        Assert.Equal(Vector4.One, document.Materials[0].BaseColor);
        Assert.Null(document.Materials[1].Texture);
        var sampler = Assert.Single(document.Samplers);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MinFilter);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MagFilter);

        // The portable UVs divide by the image's 4 x 2 texels and the solid swatch's 32, against the 64 fallback.
        var fallback = XnGineModelTestSupport.Read(mesh, XnGineModelTestSupport.Game("daggerfall")).Document;
        AssertUvScale(document, fallback, 0, 16f, 32f);
        AssertUvScale(document, fallback, 1, 2f, 2f);

        Assert.Equal(new[] { SceneElementKind.Image }, XnGineModelTestSupport.Rows(document, XnGineModelTextures.TextureKind)
            .Select(static r => r.Target.Kind).ToArray());
        var row = JsonNode.Parse(Assert.Single(XnGineModelTestSupport.Rows(document, XnGineModelTextures.TextureKind)).PayloadJson)!;
        Assert.Equal(source.Original.Sha256, row["original"]!["sha256"]!.GetValue<string>());
        Assert.Equal(new int?[] { 0, 1 }, XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind)
            .Select(static r => r.Target.Index).ToArray());
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code is XnGineModelDiagnostics.TextureMissing or
            XnGineModelDiagnostics.TextureSizeAssumed);
    }

    [Fact]
    public void SolidKeys_SetOneIsPaletteIndex128PlusRecord_AndSetZeroIsTheRecord()
    {
        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        var mesh = Mesh(8, 0, XnGineTestTextureBuilder.Key(0, 5), XnGineTestTextureBuilder.Key(1, 5));
        var document = Read(mesh, new Dictionary<string, byte[]> { ["ART_PAL.COL"] = col },
            XnGineModelTestSupport.Game("daggerfall")).Document;

        Assert.Empty(document.Images);
        Assert.Equal(Linear(5, 250, 35), document.Materials[0].BaseColor);
        // ArtPalette's blue channel is (byte)(i * 7), which wraps for i >= 37: index 133 stores 931 mod 256 = 163.
        Assert.Equal(Linear(133, 122, unchecked((byte)(133 * 7))), document.Materials[1].BaseColor);

        // Control: set 001 read as palette index N (not 128 + N) gives another color.
        Assert.NotEqual(Linear(5, 250, 35), document.Materials[1].BaseColor);
        var solid = JsonNode.Parse(XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind)[1].PayloadJson)!;
        Assert.Equal(133, solid["solid"]!["paletteIndex"]!.GetValue<int>());
        Assert.Equal(XnGineModelTextures.SolidColorRuleId, solid["solid"]!["baseColorRule"]!.GetValue<string>());
        AssertUvScale(document, XnGineModelTestSupport.Read(mesh, XnGineModelTestSupport.Game("daggerfall")).Document, 1, 2f,
            2f);
    }

    [Fact]
    public async Task MultiFrameRecord_IsAFrame0Derivation_AndAStandardPayloadVariantClaimsLossless()
    {
        var (texture, ranges) = Texture042();
        var mesh = Mesh(8, 0, XnGineTestTextureBuilder.Key(42, 1));
        var document = Read(mesh, Companions(texture, XnGineTestTextureBuilder.ColFile(ArtPalette)),
            XnGineModelTestSupport.Game("daggerfall")).Document;

        var source = Assert.Single(document.Images).Source!;
        Assert.Null(source.StandardPayload);
        Assert.Equal(texture[ranges[1].Start..ranges[1].End], source.Original!.Content.ToArray());
        var derivation = source.Derivation!;
        Assert.Equal(XnGineModelTextures.Frame0Recipe, derivation.Recipe);
        Assert.Equal("1 images, 2 frames; image 0 frame 0 only", derivation.Reason);
        Assert.Equal(FrameA, Indices(derivation.Payload!.CopyContent()));
        Assert.Contains(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureFrame0);

        var glb = await GlbRowsAsync(document);
        Assert.Contains(glb, static r => r.Target == new SceneElementRef(SceneElementKind.Image, 0) &&
                                         r.ReasonCode == "image.produced-payload" &&
                                         r.Outcome == ModelFidelityOutcome.Degraded);
        Assert.Contains(XnGineModelTestSupport.BlenderRows(document), static r =>
            r.Target == new SceneElementRef(SceneElementKind.Image, 0) && r.ReasonCode == "image-recovery" &&
            r.Outcome == ModelFidelityOutcome.Degraded);

        // Control: the same frame-0 PNG declared as a StandardPayload is admitted as lossless, Converted, not Degraded.
        var variant = WithImageSources(document, static (_, s) => new SceneImageSource(s.Container, s.Descriptor,
            s.Original, s.Location, new SceneStandardImagePayload(s.Derivation!.Payload!, s.Derivation.Descriptor!,
                "variant", "variant"), s.DisplayTransforms, null, s.Origin, null, s.PaletteIndex));
        var variantRows = await GlbRowsAsync(variant);
        Assert.Contains(variantRows, static r => r.Target == new SceneElementRef(SceneElementKind.Image, 0) &&
                                                 r.ReasonCode == "image.reader-lossless-standard");
        Assert.DoesNotContain(variantRows, static r => r.ReasonCode == "image.produced-payload");
    }

    [Fact]
    public void Battlespire_ImagesBindTheirOwnHiclPalettes_AndSwappingThePalettesIsDetected()
    {
        var (wall, floor) = (BsiA(), BsiB());
        var mesh = Mesh(10, 0, XnGineTestTextureBuilder.BattlespireKey("wall35"),
            XnGineTestTextureBuilder.BattlespireKey("floor1"), 0xFFFF7FFE);
        var document = Read(mesh, new Dictionary<string, byte[]>
        {
            ["WALL35.BSI"] = wall.Bytes,
            ["FLOOR1.BSI"] = floor.Bytes
        }).Document;

        Assert.Equal(new[] { "wall35", "floor1" }, document.Images.Select(static i => i.Name).ToArray());
        Assert.Equal(new[] { "wall35", "floor1", "color_3fff" }, document.Materials.Select(static m => m.Name).ToArray());
        Assert.Equal(2, document.Palettes.Count);
        foreach (var (palette, fixture) in document.Palettes.Zip(new[] { wall, floor }))
        {
            // The image's own HICL, the table GAME.EXE draws it through (2026-10-08); its CMAP is kept as a table only.
            Assert.Equal((ScenePaletteEncoding.X555, XnGineModelPalettes.BsiContainer), (palette.Encoding, palette.Container));
            Assert.Equal(fixture.HighColor, palette.OriginalContent.ToArray());
            Assert.True(EntriesAreTheHiclExpansion(palette));
            Assert.Equal(("bmt.xngine.palette.hicl-x555-bit-replication/1", SceneValueProvenance.Assumed),
                (palette.ExpansionRule.Id, palette.ExpansionRule.Provenance));
            Assert.Equal(BsiAuxiliaryTables, palette.AuxiliaryTables.Select(static t => t.Name).ToArray());
            Assert.Equal(fixture.ColorMap, palette.AuxiliaryTables[0].Content.ToArray());
            Assert.Equal(fixture.LightRamp, palette.AuxiliaryTables[1].Content.ToArray());
        }

        Assert.Equal(new int?[] { 0, 1 }, document.Images.Select(static i => i.Source!.PaletteIndex).ToArray());
        Assert.True(PltesMatchTheirPalettes(document));
        Assert.Equal(wall.Bytes, document.Images[0].Source!.Original!.Content.ToArray());
        Assert.Equal(wall.Frame, Indices(document.Images[0].Source!.StandardPayload!.Payload.CopyContent()));
        Assert.Equal(floor.Frame, Indices(document.Images[1].Source!.StandardPayload!.Payload.CopyContent()));

        // Solid key 0xFFFF7FFE: the 15-bit color 0x3FFF read x555 is (15, 31, 31), widened to (123, 255, 255).
        Assert.Equal(Linear(123, 255, 255), document.Materials[2].BaseColor);
        Assert.Null(document.Materials[2].Texture);

        // Control: the two images' palette ordinals swapped; each PLTE then disagrees with the palette it names.
        var swapped = WithImageSources(document, static (index, s) => WithPalette(s, 1 - index));
        Assert.False(PltesMatchTheirPalettes(swapped));
    }

    [Fact]
    public void PaletteEntries_AreTheExpansionOfTheOriginalBytes_AndOneChangedEntryIsDetected()
    {
        var wall = BsiA();
        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        var bs = Read(Mesh(10, 0, XnGineTestTextureBuilder.BattlespireKey("wall35")),
            new Dictionary<string, byte[]> { ["WALL35.BSI"] = wall.Bytes }).Document;
        var df = Read(Mesh(8, 0, XnGineTestTextureBuilder.Key(0, 1)), new Dictionary<string, byte[]> { ["ART_PAL.COL"] = col },
            XnGineModelTestSupport.Game("daggerfall")).Document;

        var hicl = Assert.Single(bs.Palettes);
        var colPalette = Assert.Single(df.Palettes);
        Assert.True(EntriesAreTheHiclExpansion(hicl));
        Assert.True(EntriesAreTheRgb8Reading(colPalette));

        // Controls: one entry changed breaks each comparison; a plain << 3 in place of bit replication would change some
        // channel of this HICL; and the same image's CMAP read in its place is another palette.
        Assert.False(EntriesAreTheHiclExpansion(WithEntry(hicl, 17, new ScenePaletteEntry(1, 2, 3, 255))));
        Assert.False(EntriesAreTheRgb8Reading(WithEntry(colPalette, 200, new ScenePaletteEntry(0, 0, 0, 255))));
        var original = hicl.CopyOriginalContent();
        var channels = Enumerable.Range(0, 128).SelectMany(k =>
        {
            var word = (original[2 * k] | (original[2 * k + 1] << 8)) >> 1;
            return new[] { (word >> 10) & 31, (word >> 5) & 31, word & 31 };
        });
        Assert.Contains(channels, static v => (byte)(v << 3) != Expand5(v));
        Assert.NotEqual(wall.ColorMap.Select(Expand6).ToArray(), Rgb(hicl));
    }

    [Fact]
    public void Palettes_AreOnePerDistinctHiclCmapAndHtbl()
    {
        var wall = BsiA();
        // The twin draws other pixels through the same HICL, CMAP and HTBL, so only identity by those bytes (not by the
        // whole entry) gives the two images one palette; another HTBL beside the same HICL makes a second palette.
        var twin = XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(4, 4,
            [Enumerable.Reverse(wall.Frame).ToArray()], wall.ColorMap, wall.HighColor, wall.LightRamp));
        var otherRamp = XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(4, 4, [wall.Frame],
            wall.ColorMap, wall.HighColor, Enumerable.Repeat((byte)9, 64).ToArray()));
        var keys = new[] { XnGineTestTextureBuilder.BattlespireKey("wall35"), XnGineTestTextureBuilder.BattlespireKey("twin") };

        var same = Read(Mesh(10, 0, keys), new Dictionary<string, byte[]> { ["WALL35.BSI"] = wall.Bytes, ["TWIN.BSI"] = twin })
            .Document;
        Assert.Single(same.Palettes);
        Assert.Equal(new int?[] { 0, 0 }, same.Images.Select(static i => i.Source!.PaletteIndex).ToArray());

        var ramp = Read(Mesh(10, 0, keys),
            new Dictionary<string, byte[]> { ["WALL35.BSI"] = wall.Bytes, ["TWIN.BSI"] = otherRamp }).Document;
        Assert.Equal(2, ramp.Palettes.Count);
        Assert.Equal(ramp.Palettes[0].OriginalSha256, ramp.Palettes[1].OriginalSha256);
    }

    [Fact]
    public void MultiImageEntry_AndAnimatedImage_AreFrame0Derivations()
    {
        var wall = BsiA();
        var multi = XnGineTestTextureBuilder.Bsi(true,
            new XnGineTestTextureBuilder.BsiImage(4, 4, [wall.Frame], wall.ColorMap, wall.HighColor, wall.LightRamp),
            new XnGineTestTextureBuilder.BsiImage(2, 2, [[1, 2, 3, 4]], wall.ColorMap, wall.HighColor, null));
        var animated = XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(2, 2,
            [[1, 1, 1, 1], [2, 2, 2, 2], [3, 3, 3, 3]], wall.ColorMap, wall.HighColor, wall.LightRamp));
        var document = Read(Mesh(10, 0, XnGineTestTextureBuilder.BattlespireKey("multi0"),
                XnGineTestTextureBuilder.BattlespireKey("anim00")),
            new Dictionary<string, byte[]> { ["MULTI0.BSI"] = multi, ["ANIM00.BSI"] = animated }).Document;

        Assert.Equal(new[] { "2 images, 1 frames; image 0 frame 0 only", "1 images, 3 frames; image 0 frame 0 only" },
            document.Images.Select(static i => i.Source!.Derivation!.Reason).ToArray());
        Assert.All(document.Images, static i => Assert.Null(i.Source!.StandardPayload));
        Assert.Equal(wall.Frame, Indices(document.Images[0].Source!.Derivation!.Payload!.CopyContent()));
        Assert.Equal(new byte[] { 1, 1, 1, 1 }, Indices(document.Images[1].Source!.Derivation!.Payload!.CopyContent()));
        Assert.Equal(multi, document.Images[0].Source!.Original!.Content.ToArray());
        var blender = XnGineModelTestSupport.BlenderRows(document);
        foreach (var index in new[] { 0, 1 })
        {
            Assert.Contains(blender, r => r.Target == new SceneElementRef(SceneElementKind.Image, index) &&
                                          r.ReasonCode == "image-recovery" && r.Outcome == ModelFidelityOutcome.Degraded);
        }
    }

    [Fact]
    public void Inspection_DecodesNoPixel_AndBuildsNoPayload_WhileConversionDoes()
    {
        var (texture, ranges) = Texture042();
        // A Daggerfall-sized tile (DF-PLANE-UV): on the 256-unit square both gradients wrap to 0, every portable UV
        // would be (0, 0) and the TexCoord comparison at the end would see nothing.
        var mesh = DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0), XnGineTestTextureBuilder.Key(42, 1));
        var companions = Companions(texture, XnGineTestTextureBuilder.ColFile(ArtPalette));
        var options = XnGineModelTestSupport.Game("daggerfall");

        var spy = new SpyCodec();
        var inspection = Read(mesh, companions, options, ModelReadPurpose.Inspection, spy).Document;
        Assert.Equal(0, spy.Calls);
        Assert.Equal(2, inspection.Images.Count);
        for (var i = 0; i < 2; i++)
        {
            var source = inspection.Images[i].Source!;
            Assert.Equal(texture[ranges[i].Start..ranges[i].End], source.Original!.Content.ToArray());
            Assert.Null(source.StandardPayload);
            Assert.Null(source.Derivation?.Payload);
            Assert.Equal(i == 0 ? 4 : 3, source.Descriptor.Width);
        }

        Assert.Equal(XnGineModelTextures.Frame0Recipe, inspection.Images[1].Source!.Derivation!.Recipe);

        // Control: the conversion path under the same spy decodes both records and encodes both PNGs, so an inspection
        // that took it would fail the spy; its geometry and materials are the inspection's.
        var control = new SpyCodec();
        var conversion = Read(mesh, companions, options, ModelReadPurpose.Conversion, control).Document;
        Assert.Equal((2, 2), (control.TextureDecodes, control.Encodes));
        Assert.NotNull(conversion.Images[0].Source!.StandardPayload);
        Assert.Contains(conversion.Meshes[0].Primitives.SelectMany(static p => p.Vertices),
            static v => v.TexCoord != Vector2.Zero);
        Assert.Equal(conversion.Meshes[0].Primitives.SelectMany(static p => p.Vertices).Select(static v => v.TexCoord),
            inspection.Meshes[0].Primitives.SelectMany(static p => p.Vertices).Select(static v => v.TexCoord));
    }

    [Fact]
    public void ValidateStructure_RejectsAnImageNamingNoPalette()
    {
        var (texture, _) = Texture042();
        var document = Read(Mesh(8, 0, XnGineTestTextureBuilder.Key(42, 0)),
            Companions(texture, XnGineTestTextureBuilder.ColFile(ArtPalette)), XnGineModelTestSupport.Game("daggerfall")).Document;

        var outside = WithImageSources(document, (_, s) => WithPalette(s, document.Palettes.Count));
        Assert.Throws<InvalidDataException>(() => SceneValidation.ValidateStructure(outside));

        // Control: the same rebuild with the palette the reader bound validates.
        SceneValidation.ValidateStructure(WithImageSources(document, static (_, s) => WithPalette(s, 0)));
    }

    [Fact]
    public async Task NoNativeRowTargetsAPalette_AndOneWouldMoveTheBlenderPackageToRevision8()
    {
        var (texture, _) = Texture042();
        var document = Read(Mesh(8, 0, XnGineTestTextureBuilder.Key(42, 0), XnGineTestTextureBuilder.Key(1, 5)),
            Companions(texture, XnGineTestTextureBuilder.ColFile(ArtPalette)), XnGineModelTestSupport.Game("daggerfall")).Document;

        Assert.DoesNotContain(document.NativeStates, static s => s.Target.Kind == SceneElementKind.Palette);
        Assert.Equal(2, await Redguard3DcModelTestSupport.PackageVersionAsync(document, _directory, "static"));

        // The GLB writer reports the typed palette Dropped with the SA1 reason (the reason gate 1c allows on XnGine items).
        // Blender's version 1 source carrier retains the declaration, so its row is carrier Metadata, never Dropped.
        var palette = new SceneElementRef(SceneElementKind.Palette, 0);
        Assert.Contains(await GlbRowsAsync(document), r => r.Target == palette &&
                                                           r.ReasonCode == "source.palette-provenance-omitted" &&
                                                           r.Outcome == ModelFidelityOutcome.Dropped);
        var blender = XnGineModelTestSupport.BlenderRows(document);
        Assert.Contains(blender, r => r.Target == palette && r.FeatureId == "source/palette" &&
            r.ReasonCode == "palette-source-carrier-v1" && r.Outcome == ModelFidelityOutcome.Metadata);
        Assert.DoesNotContain(blender, r => r.Target.Kind == SceneElementKind.Palette &&
                                            r.Outcome == ModelFidelityOutcome.Dropped);

        // Control: one palette-targeted native row moves the package to revision 8.
        var targeted = WithNativeStates(document,
            [new SceneNativeState(palette, "bmt.test.palette", 1, "{}")]);
        Assert.Equal(8, await Redguard3DcModelTestSupport.PackageVersionAsync(targeted, _directory, "targeted"));
    }

    [Fact]
    public void RedguardTexture215_Decodes_WhileDaggerfallRefusesItByName()
    {
        var (texture, _) = XnGineTestTextureBuilder.TextureFile("hideout 1",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[9, 8, 7, 6]]));
        var col = XnGineTestTextureBuilder.ColFile(ArtPalette);
        var mesh = Mesh(8, 1714, XnGineTestTextureBuilder.Key(215, 0));

        var redguard = Read(mesh, new Dictionary<string, byte[]> { ["TEXTURE.215"] = texture, ["art_pal.col"] = col })
            .Document;
        var image = Assert.Single(redguard.Images);
        var sampler = Assert.Single(redguard.Samplers);
        Assert.Equal(SceneTextureFilter.Automatic, sampler.MinFilter);
        Assert.Equal(SceneTextureFilter.Automatic, sampler.MagFilter);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, Indices(image.Source!.StandardPayload!.Payload.CopyContent()));
        Assert.Contains(redguard.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed);
        Assert.Equal(9, DaggerfallTextureFile.DecodeRecord(texture, "TEXTURE.215", 0, BethesdaGame.Redguard).Frames[0].Indices[0]);

        // Control: the same file under Daggerfall is refused by name, in the parser and in the reader.
        Assert.Throws<NotSupportedException>(() =>
            DaggerfallTextureFile.DecodeRecord(texture, "TEXTURE.215", 0, BethesdaGame.Daggerfall));
        var daggerfall = Read(mesh, new Dictionary<string, byte[]> { ["TEXTURE.215"] = texture, ["ART_PAL.COL"] = col },
            XnGineModelTestSupport.Game("daggerfall")).Document;
        Assert.Empty(daggerfall.Images);
        Assert.Contains(daggerfall.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing &&
                                                           DiagnosticText(d).Contains("refused by name", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingCompanions_KeepPlaceholders_AndTheAllowanceRefusesALargerRead()
    {
        var mesh = Mesh(8, 0, XnGineTestTextureBuilder.Key(42, 0));
        var missing = Read(mesh, new Dictionary<string, byte[]>(), XnGineModelTestSupport.Game("daggerfall")).Document;
        Assert.Empty(missing.Images);
        Assert.Empty(missing.Palettes);
        Assert.Equal(("TEXTURE.042#0", Vector4.One), (missing.Materials[0].Name, missing.Materials[0].BaseColor));
        Assert.Contains(missing.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing &&
                                                         DiagnosticText(d).Contains("TEXTURE.042 was not found", StringComparison.Ordinal));
        Assert.Contains(missing.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureSizeAssumed);

        var (texture, _) = Texture042();
        var companions = Companions(texture, XnGineTestTextureBuilder.ColFile(ArtPalette));
        var small = Read(mesh, companions, XnGineModelTestSupport.Game("daggerfall"), allowance: texture.Length - 1).Document;
        Assert.Empty(small.Images);
        Assert.Contains(small.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing &&
                                                       DiagnosticText(d).Contains("companion allowance", StringComparison.Ordinal));

        // Control: the allowance is one budget for the whole read, not one per file. With room for TEXTURE.042 and 775
        // bytes more, the texture loads and the 776-byte ART_PAL.COL no longer fits what is left, so no image results; a
        // per-file allowance would read both and resolve the image.
        var perRead = Read(mesh, companions, XnGineModelTestSupport.Game("daggerfall"), allowance: texture.Length + 775)
            .Document;
        Assert.Empty(perRead.Images);
        Assert.Contains(perRead.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing &&
                                                         DiagnosticText(d).Contains("left of the read's", StringComparison.Ordinal));

        // Control: an allowance that holds both files resolves the texture.
        var enough = Read(mesh, companions, XnGineModelTestSupport.Game("daggerfall"), allowance: texture.Length + 776).Document;
        Assert.Single(enough.Images);
    }

    /// <summary>
    ///     RG-3DC R6: a <c>.3DC</c>'s textured keys bind their TEXTURE record like a static <c>.3D</c>'s (the UVs are
    ///     recovered, so nothing is left untextured): TEXTURE.003 record 2 decodes once and its material carries the image;
    ///     the solid key takes its palette color. Control: without a palette the solid key is a placeholder;
    ///     its UVs use the 64-pixel fallback instead of the resolved 32-pixel swatch.
    /// </summary>
    [Fact]
    public void RedguardStack_TakesSolidColors_AndBindsTexturedKeys()
    {
        var builder = new Redguard3DcTestStackBuilder { ZeroPlaneData = true };
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(0, 0, 256);
        builder.AddPlane(XnGineTestTextureBuilder.Key(0, 5), [(0, 0, 0), (1, 64, 0), (2, 0, 64)]);
        builder.AddPlane(XnGineTestTextureBuilder.Key(3, 2), [(0, 0, 0), (2, 0, 64), (1, 64, 0)]);
        builder.AddFrame([(0, 0, 0), (1, 0, 0), (0, 0, 1)]);
        var stack = builder.Build();
        var (texture, _) = XnGineTestTextureBuilder.TextureFile("set 3",
            new XnGineTestTextureBuilder.TextureRecord(1, 1, [[1]]), new XnGineTestTextureBuilder.TextureRecord(1, 1, [[2]]),
            new XnGineTestTextureBuilder.TextureRecord(1, 1, [[3]]));

        var spy = new SpyCodec();
        var document = Read3Dc(stack, new Dictionary<string, byte[]>
        {
            ["art_pal.col"] = XnGineTestTextureBuilder.ColFile(ArtPalette),
            ["TEXTURE.003"] = texture
        }, spy).Document;

        Assert.Equal(1, spy.TextureDecodes);
        Assert.Single(document.Images);
        Assert.Single(document.Palettes);
        Assert.Equal(Linear(5, 250, 35), document.Materials[0].BaseColor);
        Assert.Equal("TEXTURE.003#2", document.Materials[1].Name);
        Assert.NotNull(document.Materials[1].Texture);
        Assert.Contains(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed);

        // The solid plane's stored 64 words decode to four texels. A resolved solid swatch is 32 pixels;
        // without its palette the missing-texture path uses 64. Binding images must not force both to one size.
        Assert.Equal(new[] { Vector2.Zero, new Vector2(0.125f, 0), new Vector2(0.125f, 0.125f) },
            document.Meshes[0].Primitives[0].Vertices.Select(static v => v.TexCoord));
        var bare = Read3Dc(stack, new Dictionary<string, byte[]>(), new SpyCodec()).Document;
        Assert.Equal(Vector4.One, bare.Materials[0].BaseColor);
        Assert.Equal(new[] { Vector2.Zero, new Vector2(0.0625f, 0), new Vector2(0.0625f, 0.0625f) },
            bare.Meshes[0].Primitives[0].Vertices.Select(static v => v.TexCoord));
        // This fixture's textured plane has zero gradient words; both paths retain those zero coordinates.
        Assert.All(document.Meshes[0].Primitives[1].Vertices, static v => Assert.Equal(Vector2.Zero, v.TexCoord));
        Assert.All(bare.Meshes[0].Primitives[1].Vertices, static v => Assert.Equal(Vector2.Zero, v.TexCoord));
    }

    /// <summary>
    ///     Test 19 (RG-3DC R7, owner call 7.4): a loose Redguard mesh, which names no map, is drawn through
    ///     <c>redguard.col</c>, the palette RG.EXE holds before any world (C8), when it is there, and through
    ///     <c>art_pal.col</c> otherwise. The solid key (0, 5) takes entry 5 of whichever applies: (5, 0, 9) from
    ///     redguard.col, (5, 250, 35) from art_pal.col. Near miss: the former rule (art_pal.col first) gives the latter with
    ///     both present.
    /// </summary>
    [Fact]
    public void LooseRedguardStack_TakesRedguardCol_BeforeArtPal()
    {
        var builder = new Redguard3DcTestStackBuilder { ZeroPlaneData = true };
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(0, 0, 256);
        builder.AddPlane(XnGineTestTextureBuilder.Key(0, 5), [(0, 0, 0), (1, 64, 0), (2, 0, 64)]);
        builder.AddFrame([(0, 0, 0), (1, 0, 0), (0, 0, 1)]);
        var stack = builder.Build();
        var startup = XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, 0, 9)));
        var artPal = XnGineTestTextureBuilder.ColFile(ArtPalette);

        var both = Read3Dc(stack, new Dictionary<string, byte[]> { ["redguard.col"] = startup, ["art_pal.col"] = artPal },
            new SpyCodec()).Document;
        Assert.Equal(startup, Assert.Single(both.Palettes).OriginalContent.ToArray());
        Assert.Equal(Linear(5, 0, 9), both.Materials[0].BaseColor);
        Assert.NotEqual(Linear(5, 250, 35), both.Materials[0].BaseColor);

        var artOnly = Read3Dc(stack, new Dictionary<string, byte[]> { ["art_pal.col"] = artPal }, new SpyCodec()).Document;
        Assert.Equal(artPal, Assert.Single(artOnly.Palettes).OriginalContent.ToArray());
        Assert.Equal(Linear(5, 250, 35), artOnly.Materials[0].BaseColor);
    }

    [Fact]
    public async Task RedguardRobSegment_TakesItsWorldPalette_ThenItsStemPalette_ThenArtPal()
    {
        using var fixture = new ClassicContainerFixture();
        var root = Path.Combine(_directory, "Redguard");
        var art = Path.Combine(root, "3dart");
        Directory.CreateDirectory(art);
        var mesh = Mesh(8, 1714, XnGineTestTextureBuilder.Key(1, 2));
        File.Copy(fixture.WriteRob(("GR_COMP", 0u, mesh)), Path.Combine(art, "ISLAND.ROB"));
        var island = XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(static i => ((byte)(i / 2), 0, 0)));
        var fallback = XnGineTestTextureBuilder.ColFile(ArtPalette);
        await File.WriteAllBytesAsync(Path.Combine(art, "island.col"), island, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(art, "art_pal.col"), fallback, TestContext.Current.CancellationToken);
        var worldIni = Path.Combine(root, "WORLD.INI");
        await File.WriteAllTextAsync(worldIni, "[world]\nworld_map[1]=MAPS\\ISLAND.rgm\nworld_palette[1]=3DART\\island.COL\n",
            TestContext.Current.CancellationToken);

        var world = await ReadRobAsync(fixture, art);
        Assert.Equal(island, Assert.Single(world.Palettes).OriginalContent.ToArray());
        Assert.DoesNotContain(world.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed);
        var selection = JsonNode.Parse(XnGineModelTestSupport.Rows(world, XnGineModelTextures.MaterialKind)[0].PayloadJson)!;
        Assert.Equal("Redguard world palette", selection["paletteSelection"]!["rule"]!.GetValue<string>());

        // Controls: without the world entry the ROB stem names island.col (Assumed); without that too, art_pal.col.
        await File.WriteAllTextAsync(worldIni, "[world]\nworld_map[1]=MAPS\\OTHER.rgm\n", TestContext.Current.CancellationToken);
        var stem = await ReadRobAsync(fixture, art);
        Assert.Equal(island, Assert.Single(stem.Palettes).OriginalContent.ToArray());
        Assert.Contains(stem.Diagnostics, static d => d.Code == XnGineModelDiagnostics.PaletteAssumed);

        File.Delete(Path.Combine(art, "island.col"));
        var defaulted = await ReadRobAsync(fixture, art);
        Assert.Equal(fallback, Assert.Single(defaulted.Palettes).OriginalContent.ToArray());
    }

    /// <summary>Reads ISLAND.ROB's GR_COMP segment through the production browse source with the classic companions.</summary>
    private static async Task<ModelDocument> ReadRobAsync(ClassicContainerFixture fixture, string art)
    {
        var source = fixture.OpenArchive(Path.Combine(art, "ISLAND.ROB"));
        await using var companions = ClassicModelCompanions.OpenDataRoots([art]);
        var entry = await ClassicContainerFixture.FindEntryAsync(source, "GR_COMP.3D");
        var item = new ModelSourceItem(source, entry);
        await using var input = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        await using var cache = BethesdaModelRegistration.CreateCache();
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata,
            null, companions.ResolveAsync);
        var document = new XnGineModelReader().Read(item, context, TestContext.Current.CancellationToken).Document;
        SceneValidation.ValidateStructure(document);
        return document;
    }

    /// <summary>TEXTURE.042: record 0 single-frame 4 x 2, record 1 two frames of 3 x 2, record 2 single-frame 2 x 2.</summary>
    private static (byte[] Bytes, (int Start, int End)[] Ranges) Texture042()
    {
        return XnGineTestTextureBuilder.TextureFile("Test Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [SingleFrame]),
            new XnGineTestTextureBuilder.TextureRecord(3, 2, [FrameA, FrameB]),
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[1, 1, 2, 2]]));
    }

    /// <summary>
    ///     A diagnostic's message as text: its <c>DocumentText</c> resolved through Shared's string catalog (the type has no
    ///     <c>ToString</c> override, so <c>Message.ToString()</c> is the type name).
    /// </summary>
    private static string DiagnosticText(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static Dictionary<string, byte[]> Companions(byte[] texture, byte[] col)
    {
        return new Dictionary<string, byte[]> { ["TEXTURE.042"] = texture, ["ART_PAL.COL"] = col };
    }

    /// <summary>WALL35.BSI: a 4 x 4 raw image (indices 0 to 15), its CMAP (i + c) &amp; 63, an HICL and a 64-byte HTBL.</summary>
    private static (byte[] Bytes, byte[] Frame, byte[] ColorMap, byte[] HighColor, byte[] LightRamp) BsiA()
    {
        var frame = Enumerable.Range(0, 16).Select(static i => (byte)i).ToArray();
        var cmap = Enumerable.Range(0, 768).Select(static i => (byte)((i / 3 + i % 3) & 63)).ToArray();
        var hicl = Enumerable.Range(0, 256).Select(static i => (byte)(i ^ 0x5A)).ToArray();
        var htbl = Enumerable.Range(0, 64).Select(static i => (byte)(i * 3)).ToArray();
        return (XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(4, 4, [frame], cmap, hicl, htbl)),
            frame, cmap, hicl, htbl);
    }

    /// <summary>FLOOR1.BSI: a 2 x 2 raw image, another CMAP (3i + 5c) &amp; 63, HICL and HTBL.</summary>
    private static (byte[] Bytes, byte[] Frame, byte[] ColorMap, byte[] HighColor, byte[] LightRamp) BsiB()
    {
        byte[] frame = [3, 2, 1, 0];
        var cmap = Enumerable.Range(0, 768).Select(static i => (byte)((3 * (i / 3) + 5 * (i % 3)) & 63)).ToArray();
        var hicl = Enumerable.Range(0, 256).Select(static i => (byte)(255 - i)).ToArray();
        var htbl = Enumerable.Range(0, 32).Select(static i => (byte)(i + 100)).ToArray();
        return (XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(2, 2, [frame], cmap, hicl, htbl)),
            frame, cmap, hicl, htbl);
    }

    private static Vector4 Linear(byte r, byte g, byte b)
    {
        return new Vector4(XnGineTextureTestSupport.Linear(r), XnGineTextureTestSupport.Linear(g),
            XnGineTextureTestSupport.Linear(b), 1f);
    }

    /// <summary>Every textured vertex's UV is the fallback read's times the scale (64 over the resolved size), and some are non-zero.</summary>
    private static void AssertUvScale(ModelDocument textured, ModelDocument fallback, int primitive, float scaleU, float scaleV)
    {
        var a = textured.Meshes[0].Primitives[primitive].Vertices;
        var b = fallback.Meshes[0].Primitives[primitive].Vertices;
        Assert.Equal(b.Count, a.Count);
        Assert.Contains(b, static v => v.TexCoord != Vector2.Zero);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal(new Vector2(b[i].TexCoord.X * scaleU, b[i].TexCoord.Y * scaleV), a[i].TexCoord);
        }
    }

    /// <summary>
    ///     Whether a palette's entries are the Battlespire HICL display expansion of its original bytes, restated in
    ///     <see cref="XnGineTextureTestSupport.HiclRgb" />, alpha 255.
    /// </summary>
    private static bool EntriesAreTheHiclExpansion(ScenePalette palette)
    {
        var original = palette.CopyOriginalContent();
        if (original.Length != 256 || palette.Entries.Count != 256)
        {
            return false;
        }

        var rgb = HiclRgb(original);
        return Enumerable.Range(0, 256).All(i =>
            palette.Entries[i] == new ScenePaletteEntry(rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2], 255));
    }

    /// <summary>Whether a COL palette's entries are bytes 8 to 776 of its original, as they are, alpha 255.</summary>
    private static bool EntriesAreTheRgb8Reading(ScenePalette palette)
    {
        return palette.Entries.Count == 256 && Enumerable.Range(0, 256).All(i =>
            palette.Entries[i] == new ScenePaletteEntry(palette.OriginalContent[8 + i * 3],
                palette.OriginalContent[8 + i * 3 + 1], palette.OriginalContent[8 + i * 3 + 2], 255));
    }

    /// <summary>A copy of a palette with one entry replaced.</summary>
    private static ScenePalette WithEntry(ScenePalette palette, int index, ScenePaletteEntry entry)
    {
        var entries = palette.Entries.ToArray();
        entries[index] = entry;
        return new ScenePalette(palette.Name, palette.Encoding, palette.Container, palette.CopyOriginalContent(), entries,
            palette.ExpansionRule, palette.Location, palette.TransparentIndices, palette.TransparencyRule,
            palette.AuxiliaryTables);
    }

    /// <summary>Whether every image's PNG PLTE holds exactly the entries of the palette its source names.</summary>
    private static bool PltesMatchTheirPalettes(ModelDocument document)
    {
        return document.Images.All(image => image.Source!.PaletteIndex is { } index &&
                                            Plte(image.Source.StandardPayload!.Payload.CopyContent())
                                                .SequenceEqual(Rgb(document.Palettes[index])));
    }
}
