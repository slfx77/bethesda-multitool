using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     The auxiliary tables a Battlespire BSI palette declares (<see cref="XnGineModelPalettes.AddBsi" />): the palette is
///     the image's <c>HICL</c> and its <c>CMAP</c> is retained as a table that nothing applies (2026-10-08); an
///     8,192-byte <c>HTBL</c> is declared as GAME.EXE reads it, 32 rows of 128 x555 words with the light-ramp rule
///     (corrected 2026-10-08 from the "16 x 256" near miss), and an HTBL of any other length claims no shape at all.
/// </summary>
public sealed class XnGineModelPalettesTests
{
    private static readonly byte[] ColorMap = Enumerable.Range(0, 768).Select(static i => (byte)((i / 3 + i % 3) & 63)).ToArray();

    private static readonly byte[] HighColor = Enumerable.Range(0, 256).Select(static i => (byte)(i & 0xFE)).ToArray();

    /// <summary>The tables a BSI palette keeps beside its HICL entries: the CMAP and the HTBL light ramp.</summary>
    private static readonly string[] BsiAuxiliaryTables = ["CMAP", "HTBL"];

    private static ScenePalette Palette(byte[] lightRamp)
    {
        var bytes = XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [[0, 2, 4, 6]], ColorMap, HighColor, lightRamp));
        var header = Assert.Single(BsiFile.ReadHeaders(bytes, "WALL35.BSI").Images);
        var source = new InMemoryAssetSource();
        var item = new ModelSourceItem(source, source.Add("gamedata/WALL35.BSI", bytes));
        var file = new XnGineCompanionFile("WALL35.BSI", item, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var palettes = new XnGineModelPalettes();

        Assert.Equal(0, palettes.AddBsi(file, header, out var reason));
        Assert.Null(reason);
        return Assert.Single(palettes.Palettes);
    }

    [Fact]
    public void AnEightKilobyteHtbl_IsDeclaredAs32RowsOf128X555Words_WithTheLightRampRule()
    {
        var lightRamp = Enumerable.Range(0, 8192).Select(static i => (byte)(i * 5)).ToArray();
        var palette = Palette(lightRamp);

        Assert.Equal(BsiAuxiliaryTables, palette.AuxiliaryTables.Select(static t => t.Name).ToArray());
        var table = palette.AuxiliaryTables[1];
        Assert.Equal("bmt.bsi.htbl/32x128xu16le-x555", table.Encoding);
        Assert.Equal(XnGineModelPalettes.LightRampEncoding, table.Encoding);
        var rule = table.Interpretation;
        Assert.NotNull(rule);
        Assert.Equal(("bmt.bsi.htbl-light-ramp/2", SceneValueProvenance.ReverseEngineered), (rule.Id, rule.Provenance));
        Assert.Contains("HICL >> 1", rule.Evidence, StringComparison.Ordinal);
        Assert.Equal(lightRamp, table.Content.ToArray());

        // The HICL is the palette's original, no longer a table; the CMAP is retained as one and declared unread.
        Assert.Equal(ScenePaletteEncoding.X555, palette.Encoding);
        Assert.Equal(HighColor, palette.OriginalContent.ToArray());
        var cmap = palette.AuxiliaryTables[0];
        var cmapRule = cmap.Interpretation;
        Assert.NotNull(cmapRule);
        Assert.Equal(("bmt.bsi.cmap/256xrgb6", "bmt.bsi.cmap-unread/1", SceneValueProvenance.ReverseEngineered),
            (cmap.Encoding, cmapRule.Id, cmapRule.Provenance));
        Assert.Equal(ColorMap, cmap.Content.ToArray());
    }

    [Fact]
    public void AnHtblOfAnotherLength_ClaimsNoShape()
    {
        var lightRamp = Enumerable.Range(0, 64).Select(static i => (byte)(i * 3)).ToArray();
        var table = Palette(lightRamp).AuxiliaryTables[1];

        Assert.Equal("HTBL", table.Name);
        Assert.Equal("bmt.bsi.htbl/bytes", table.Encoding);
        Assert.Null(table.Interpretation);
        Assert.Equal(lightRamp, table.Content.ToArray());
    }
}
