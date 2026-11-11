using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire.Bs6SceneLightingFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The registered Battlespire reader's export light option (LIT-EXPORT stage 1, <see cref="ClassicExportLight" />) on
///     the synthetic level of <see cref="Bs6SceneLightingFixtures.LevelWithLight" />, read as a conversion with a
///     <c>LEVELS.TXT</c> beside it. Worked out here from the lighting doc, independently of the reader: the level's own line
///     is line 2 (<c>level.bs6 ... 1024</c>, A 1,024); line 1 names another level with ambient 31,000 (A 16,128, every face
///     at row 31), so a reader that takes the first line instead of the level's own fails every row below. At A 1,024 the
///     LITD light (I' 2,048, slope 8) one unit in front of the first lamp lifts its planes 0, 2 and 3 from row 2 to row 5
///     (plane 1, byte 63, is at 0x3F00); the second lamp, 100 units off, keeps rows 2 and 31; the near torch draws row 4 and
///     the far one row 2 (the same figures <see cref="Bs6ScenePointLightTests" /> pins for the world view's read).
/// </summary>
/// <remarks>
///     <para>
///         The export's triangles, counted here: each lamp plane is one triangle; the near lamp's planes 0, 2 and 3 register
///         the light (no proved bound: the per-pixel light baked at the centroid) and its plane 1 is at full light (exact);
///         the far lamp's four textured planes register nothing (exact); the solid plane 4 keeps its read colour and is not
///         counted; each drawn torch is a quad of two triangles, and no flat row is called exact. So 1 + 4 = 5 exact and
///         3 + 2 x 2 = 7 without a proved bound.
///     </para>
///     <para>
///         What stays as it was: the world view's lit read (a reader created with a light) keeps texel 0 opaque and the read
///         samplers (<see cref="ExportSamplesNearest_WhileTheWorldViewKeepsItsSamplersAndOpaqueTexelZero" />, beside
///         <see cref="Bs6SceneLightingTests.Variants_AreTheRowPalette_AndRow31IsTheReadImage" />, which pins its row-31
///         variant as the read image byte for byte); the registered reader without the option (the Assets pane, inspection,
///         <c>mesh info</c>) and with <c>none</c> builds exactly the document it built before
///         (<see cref="LightNone_IsTheUnlitDocument" />, beside <see cref="Bs6SceneLightingTests.UnlitReads_AreNeverLit" />).
///     </para>
/// </remarks>
public sealed class Bs6SceneModelReaderLightOptionTests
{
    /// <summary>LEVELS.TXT line 1: another level, ambient 31,000 (A 16,128).</summary>
    private const string OtherLine = "OTHER.BS6\tDm1\t1336\tNNF\txxxx\t555\t31000";

    /// <summary>LEVELS.TXT line 2 when it follows <see cref="OtherLine" />: the fixture level, ambient 1,024.</summary>
    private const string LevelLine = "level.bs6\tLv1\t1336\tNNF\txxxx\t555\t1024";

    /// <summary>
    ///     Every unlit material of the export, ordered: the near lamp's metl@row05, wall@row05 and wall@row31, the far lamp's
    ///     metl@row02, wall@row02 and wall@row31, the torches' torch@row04 and torch@row02.
    /// </summary>
    private static readonly string[] LitMaterials =
    [
        "metl@row02", "metl@row05", "torch@row02", "torch@row04", "wall@row02", "wall@row05", "wall@row31", "wall@row31"
    ];

    /// <summary>The fixture texels (as <see cref="Bs6SceneLightingFixtures" /> writes them).</summary>
    private static readonly byte[] Texels = [0, 2, 4, 6];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The default export (<c>--light game</c>) is lit by the level's own LEVELS.TXT line: its materials are the
    ///     <c>@row</c> variants, and the faces near the light take a HIGHER row (row 5, more light) than the same faces of
    ///     the far lamp (row 2); the light row is first, Degraded, names the state, the line, A, what is dropped and the
    ///     counts worked out in the remarks. Near misses: the unlit reader (no <c>@row</c> material), the first line's A
    ///     16,128 (every material at row 31), and a reader that ignores the option (no light row first).
    /// </summary>
    [Fact]
    public void DefaultExport_IsLit()
    {
        var document = Read(F.LevelWithLight(), Companions(LevelsTxt(OtherLine, LevelLine)),
            ClassicExportLight.GameValue);

        Assert.Equal(LitMaterials, document.Materials.Where(static material => material.Unlit)
            .Select(static material => material.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, document.Materials.Count(static material => material.Name == "color_3fff" && !material.Unlit));

        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        var text = Text(row);
        Assert.Contains("in state default (Battlespire LEVEL, LEVELS.TXT line 2 (Lv1), 7th token '1024' = 1024, " +
                        "A 1024, not under water;", text, StringComparison.Ordinal);
        Assert.Contains("Triangles: 5 exact, 0 approximated", text, StringComparison.Ordinal);
        Assert.Contains("7 without a proved bound", text, StringComparison.Ordinal);
        Assert.Contains("post ChannelTables", text, StringComparison.Ordinal);
        Assert.Contains("under-water state", text, StringComparison.Ordinal);
        Assert.Contains("Outcome Degraded", text, StringComparison.Ordinal);
        Assert.Single(document.Diagnostics, static diagnostic => diagnostic.Code == ClassicExportLight.BakedCode);

        using var lighting = Lighting(document);
        var export = lighting.RootElement.GetProperty("export");
        Assert.Equal((5, 7), (export.GetProperty("exactTriangles").GetInt32(),
            export.GetProperty("unsupportedTriangles").GetInt32()));
        Assert.Equal(2, lighting.RootElement.GetProperty("line").GetInt32());
        Assert.Equal(1024, lighting.RootElement.GetProperty("a").GetInt32());
    }

    /// <summary>
    ///     A colour-keyed texture (WALL with BHDR +8 bit 0 set) and every drawn flat write texel 0 transparent in the
    ///     export, as GAME.EXE's span routines skip it: the near lamp's wall@row05 keeps the read image's indices and row 5's
    ///     colours (worked out by the ramp rule in the fixtures) with alpha 0 at index 0 only, alpha meaning Coverage, its
    ///     materials Mask; the torch's row-4 variant likewise; METL, which carries no key, stays opaque. Near misses: the
    ///     world view's variants (texel 0 opaque) and keying every mesh texture (METL Mask).
    /// </summary>
    [Fact]
    public void ColorKeyedTexture_Texel0Transparent()
    {
        var companions = Companions(LevelsTxt(LevelLine));
        companions["WALL.BSI"] = KeyedWall();
        var document = Read(F.LevelWithLight(), companions, ClassicExportLight.GameValue);

        var wall = Assert.Single(document.Images, static image => image.Name == "wall@row05");
        var keyed = ScenePaletteIndexImage.Decode(F.Png(wall));
        var read = ScenePaletteIndexImage.Decode(F.Png(document.Images.First(static image => image.Name == "wall")));
        Assert.Equal(read.Indices.ToArray(), keyed.Indices.ToArray());
        Assert.Equal(F.ExpectedPlte(F.WallColour, 5), Rgb(keyed.Palette));
        Assert.Equal(0, keyed.Palette[0].A);
        Assert.All(keyed.Palette.Skip(1), static entry => Assert.Equal(255, entry.A));
        Assert.Equal(SceneAlphaMeaning.Coverage, Assert.IsType<SceneImageSource>(wall.Source).Descriptor.AlphaMeaning);
        Assert.All(document.Materials.Where(static material => material.Name.StartsWith("wall@", StringComparison.Ordinal)),
            static material => Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode));

        var torch = ScenePaletteIndexImage.Decode(F.Png(Assert.Single(document.Images,
            static image => image.Name == "torch@row04")));
        Assert.Equal(0, torch.Palette[0].A);
        Assert.All(torch.Palette.Skip(1), static entry => Assert.Equal(255, entry.A));
        Assert.Equal(SceneAlphaMode.Mask,
            Assert.Single(document.Materials, static material => material.Name == "torch@row04").AlphaMode);

        var metal = ScenePaletteIndexImage.Decode(F.Png(Assert.Single(document.Images,
            static image => image.Name == "metl@row05")));
        Assert.All(metal.Palette, static entry => Assert.Equal(255, entry.A));
        Assert.Equal(SceneAlphaMode.Opaque,
            Assert.Single(document.Materials, static material => material.Name == "metl@row05").AlphaMode);
    }

    /// <summary>
    ///     A level no LEVELS.TXT line names (L4_OLD-shaped: the table names only another level) exports unlit with the
    ///     not-applied row first: the document is the plain unlit read with that row put first, byte for byte in the model
    ///     JSON. A level with no LEVELS.TXT beside it says so in the reason. Near miss: falling back to the table's first
    ///     line would light the level at A 16,128 (unlit materials, another document).
    /// </summary>
    [Fact]
    public void NoLevelsRow_IsUnlitWithReason()
    {
        var companions = Companions(LevelsTxt(OtherLine));
        var export = Read(F.LevelWithLight(), companions, ClassicExportLight.GameValue);
        var plain = Read(F.LevelWithLight(), companions, null);

        var row = export.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Warning, row.Severity);
        Assert.Equal("The game's light is not applied: no LEVELS.TXT line names this level.", Text(row));
        Assert.DoesNotContain(export.Materials, static material => material.Unlit);
        Assert.Equal(Json(ClassicExportLight.WithRow(plain,
            ClassicExportLight.NotAppliedRow(ClassicExportLight.NoLevelsLineReason))), Json(export));

        var noTable = Read(F.LevelWithLight(), F.Companions(), ClassicExportLight.GameValue);
        Assert.Equal("The game's light is not applied: no LEVELS.TXT line names this level (no LEVELS.TXT answers " +
                     "beside the level).", Text(noTable.Diagnostics[0]));
        Assert.DoesNotContain(noTable.Materials, static material => material.Unlit);
    }

    /// <summary>
    ///     <c>--light none</c> reads exactly the document the reader reads without the option (the Assets pane's and
    ///     <c>mesh info</c>'s), byte for byte in the model JSON, with no light row (the workflow adds the unlit export's row);
    ///     an inspection with <c>game</c> is never lit and equals the inspection without the option; an unknown value is
    ///     refused. Near misses: lighting on <c>none</c> or on an inspection, or a row added by the reader.
    /// </summary>
    [Fact]
    public void LightNone_IsTheUnlitDocument()
    {
        var companions = Companions(LevelsTxt(LevelLine));
        var none = Read(F.LevelWithLight(), companions, ClassicExportLight.NoneValue);
        var absent = Read(F.LevelWithLight(), companions, null);

        Assert.Equal(Json(absent), Json(none));
        Assert.DoesNotContain(none.Materials, static material => material.Unlit);
        Assert.DoesNotContain(none.Diagnostics, static diagnostic =>
            diagnostic.Code is ClassicExportLight.BakedCode or ClassicExportLight.NotAppliedCode);

        var inspected = Read(F.LevelWithLight(), companions, ClassicExportLight.GameValue, ModelReadPurpose.Inspection);
        var inspectedAbsent = Read(F.LevelWithLight(), companions, null, ModelReadPurpose.Inspection);
        Assert.Equal(Json(inspectedAbsent), Json(inspected));
        Assert.DoesNotContain(inspected.Materials, static material => material.Unlit);

        Assert.Throws<ArgumentException>(() => Read(F.LevelWithLight(), companions, "bright"));
    }

    /// <summary>
    ///     Every export material bound to a variant samples Nearest with the read sampler's wraps (Repeat), and the
    ///     export's lighting row states the export's omissions; the world view's lit read of the same level and companions
    ///     (a reader created with the light, no option) keeps the read sampler (Automatic), texel 0 opaque on the keyed WALL
    ///     and on the torch, every lit material Opaque, the variants' omissions, and no light row. Near misses: Nearest set
    ///     on the shared read sampler (the world view would sample Nearest), or no Nearest on the export.
    /// </summary>
    [Fact]
    public void ExportSamplesNearest_WhileTheWorldViewKeepsItsSamplersAndOpaqueTexelZero()
    {
        var companions = Companions(LevelsTxt(LevelLine));
        companions["WALL.BSI"] = KeyedWall();
        var export = Read(F.LevelWithLight(), companions, ClassicExportLight.GameValue);
        var world = F.Read(F.LevelWithLight(), companions, new BattlespireLevelLight(F.Ambient, "fixture LEVELS.TXT line"));

        var exported = export.Materials.Where(static material => material.Unlit).ToList();
        Assert.Equal(LitMaterials.Length, exported.Count);
        foreach (var material in exported)
        {
            var sampler = export.Samplers[Assert.NotNull(material.Texture).SamplerIndex];
            Assert.Equal((SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest), (sampler.WrapU, sampler.WrapV, sampler.MinFilter, sampler.MagFilter));
            Assert.Null(sampler.Anisotropy);
        }

        var drawn = world.Materials.Where(static material => material.Unlit).ToList();
        Assert.Equal(LitMaterials, drawn.Select(static material => material.Name).Order(StringComparer.Ordinal));
        foreach (var material in drawn)
        {
            var sampler = world.Samplers[Assert.NotNull(material.Texture).SamplerIndex];
            Assert.Equal((SceneTextureFilter.Automatic, SceneTextureFilter.Automatic),
                (sampler.MinFilter, sampler.MagFilter));
            Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        }

        foreach (var name in new[] { "wall@row05", "torch@row04" })
        {
            var image = ScenePaletteIndexImage.Decode(F.Png(Assert.Single(world.Images, image => image.Name == name)));
            Assert.All(image.Palette, static entry => Assert.Equal(255, entry.A));
        }

        Assert.DoesNotContain(world.Diagnostics, static diagnostic =>
            diagnostic.Code is ClassicExportLight.BakedCode or ClassicExportLight.NotAppliedCode);
        using var worldRow = Lighting(world);
        Assert.Equal(Bs6SceneLighting.OmissionsNote, worldRow.RootElement.GetProperty("omissions").GetString());
        Assert.False(worldRow.RootElement.TryGetProperty("export", out _));
        using var exportRow = Lighting(export);
        Assert.Equal(Bs6SceneLighting.ExportOmissionsNote, exportRow.RootElement.GetProperty("omissions").GetString());
    }

    /// <summary>Reads a level through the registered reader as a conversion (or another purpose), with the light option.</summary>
    private static ModelDocument Read(byte[] level, IReadOnlyDictionary<string, byte[]> companions, string? light,
        ModelReadPurpose purpose = ModelReadPurpose.Conversion)
    {
        var source = new InMemoryAssetSource("light-option-level");
        foreach (var pair in companions)
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("LEVEL.BS6", level));
        var options = light is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { [ClassicExportLight.AppOption] = light };
        using var stream = new MemoryStream(level, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, options,
                purpose: purpose);
            var document = new Bs6SceneModelReader(XnGineTextureCodec.Instance).Read(item, context, Token).Document;
            SceneValidation.ValidateStructure(document, Token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The fixture's companions with a LEVELS.TXT beside the level.</summary>
    private static Dictionary<string, byte[]> Companions(byte[] levelsTxt)
    {
        var companions = F.Companions();
        companions["LEVELS.TXT"] = levelsTxt;
        return companions;
    }

    /// <summary>A LEVELS.TXT of the given lines (Latin-1, LF), numbered from 1.</summary>
    private static byte[] LevelsTxt(params string[] lines)
    {
        return Encoding.Latin1.GetBytes(string.Join('\n', lines) + "\n");
    }

    /// <summary>
    ///     WALL.BSI as <see cref="Bs6SceneLightingFixtures.Bsi" /> writes it (the same texels, HICL, ramp and colour map),
    ///     with its colour key set (BHDR +8 bit 0).
    /// </summary>
    private static byte[] KeyedWall()
    {
        var highColor = new byte[256];
        var ramp = new byte[8192];
        for (var k = 0; k < 128; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(highColor.AsSpan(k * 2), (ushort)(F.WallColour(k) << 1));
            for (var row = 0; row < 32; row++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(ramp.AsSpan((row * 128 + k) * 2),
                    RampWord(F.WallColour(k), row));
            }
        }

        var colorMap = Enumerable.Range(0, 768).Select(static n => (byte)(n % 64)).ToArray();
        return XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [Texels], colorMap, highColor, ramp, Flags: 1));
    }

    /// <summary>The retail ramp rule: row r channel c = floor(H_c x (r + 1) / 32).</summary>
    private static ushort RampWord(ushort colour, int row)
    {
        return (ushort)((Ramp((colour >> 10) & 31, row) << 10) | (Ramp((colour >> 5) & 31, row) << 5) |
                        Ramp(colour & 31, row));
    }

    private static int Ramp(int channel, int row)
    {
        return channel * (row + 1) / 32;
    }

    /// <summary>A palette's RGB bytes, entry by entry.</summary>
    private static byte[] Rgb(IReadOnlyList<ScenePaletteEntry> palette)
    {
        var rgb = new byte[palette.Count * 3];
        for (var i = 0; i < palette.Count; i++)
        {
            rgb[i * 3] = palette[i].R;
            rgb[i * 3 + 1] = palette[i].G;
            rgb[i * 3 + 2] = palette[i].B;
        }

        return rgb;
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static JsonDocument Lighting(ModelDocument document)
    {
        return JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
    }

    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        return output.ToArray();
    }
}
