using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     DF1995-TEXTURES T3 (the mesh texture source): <see cref="DaggerfallMeshTextureSource" />, which the mesh pane, the
///     gallery tile, the level pane and <c>classic block export</c> texture Daggerfall through, reads ART_PAL.COL when the
///     directory holds one and otherwise PAL.RAW (<see cref="DaggerfallTexturePalette" />), says which
///     (<see cref="DaggerfallMeshTextureSource.PaletteFile" />), never reads PAL.PAL, and the preview's notes name what
///     was looked for. Near miss, the base: without ART_PAL.COL nothing resolved, PAL.RAW beside it or not, and the
///     absent note named ART_PAL.COL alone.
/// </summary>
/// <remarks>
///     Companions from <see cref="XnGineTestTextureBuilder" />, which shares no code with the readers. PAL.RAW's entry i is
///     (i &amp; 63, 5i &amp; 63, 63 - (i &amp; 63)), 6-bit; its expected colors are widened by an independent restatement
///     of bit replication (<see cref="XnGineTextureTestSupport.Expand6" />). ART_PAL.COL's entry i is (i, 255 - i, 7i mod
///     256), full-range, as <see cref="DaggerfallMeshTextureSourceTests" /> writes it.
/// </remarks>
public sealed class DaggerfallTexturePaletteTests : IDisposable
{
    private static readonly byte[] PalRaw =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)(i & 63), (byte)((i * 5) & 63), (byte)(63 - (i & 63))));

    private static readonly byte[] ArtPalette =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-dftex-palraw-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     PAL.RAW alone: record 0 of TEXTURE.112 (2 x 2, indices 9, 8, 7, 6) decodes through PAL.RAW, each component
    ///     bit-replicated, and the source names PAL.RAW as its palette. Near miss, the base: null (no ART_PAL.COL).
    /// </summary>
    [Fact]
    public void PalRawAlone_DrawsTheRecord_AndNamesTheFile()
    {
        var folder = Folder("raw", ("PAL.RAW", PalRaw));
        var source = new DaggerfallMeshTextureSource(folder);

        var wall = source.ResolveDecoded(112, 0);

        Assert.NotNull(wall);
        Assert.Equal((2, 2), (wall.Width, wall.Height));
        Assert.Equal(Expected(PalRaw, true, 9, 8, 7, 6), wall.Pixels);
        Assert.True(source.HasPalette);
        Assert.Equal(DaggerfallTexturePalette.RawFileName, source.PaletteFile);
        Assert.Null(source.PaletteRefusal);
        Assert.NotNull(source.Resolve(112, 0));
    }

    /// <summary>
    ///     ART_PAL.COL and PAL.RAW together: ART_PAL.COL wins, read as before (full-range entries), so every build that
    ///     ships it (all but the two 1995 demos) draws exactly as before. Control: passes on the base too.
    /// </summary>
    [Fact]
    public void ArtPalCol_WinsWhenPresent()
    {
        var folder = Folder("both", ("PAL.RAW", PalRaw), ("ART_PAL.COL", XnGineTestTextureBuilder.ColFile(ArtPalette)));
        var source = new DaggerfallMeshTextureSource(folder);

        Assert.Equal(Expected(ArtPalette, false, 9, 8, 7, 6), source.ResolveDecoded(112, 0)!.Pixels);
        Assert.Equal(DaggerfallTexturePalette.ColFileName, source.PaletteFile);
    }

    /// <summary>
    ///     PAL.PAL alone (a valid 776-byte COL file the demos ship and no demo executable names) is never read: nothing
    ///     resolves, there is no palette and no file is named. Control: passes on the base too.
    /// </summary>
    [Fact]
    public void PalPalAlone_IsNeverRead()
    {
        var folder = Folder("palpal", ("PAL.PAL", XnGineTestTextureBuilder.ColFile(ArtPalette)));
        var source = new DaggerfallMeshTextureSource(folder);

        Assert.Null(source.ResolveDecoded(112, 0));
        Assert.False(source.HasPalette);
        Assert.Null(source.PaletteFile);
        Assert.Null(source.PaletteRefusal);
    }

    /// <summary>
    ///     A PAL.RAW that is not a 6-bit 768-byte palette (a component of 64; a 776-byte file) leaves the source without a
    ///     palette and says why, and the preview's note carries that reason after naming the missing ART_PAL.COL.
    /// </summary>
    [Fact]
    public void AMalformedPalRaw_IsRefusedWithItsReason()
    {
        var bright = (byte[])PalRaw.Clone();
        bright[30] = 64;
        var component = new DaggerfallMeshTextureSource(Folder("bright", ("PAL.RAW", bright)));
        var length = new DaggerfallMeshTextureSource(Folder("long", ("PAL.RAW", new byte[776])));

        Assert.False(component.HasPalette);
        Assert.Null(component.ResolveDecoded(112, 0));
        Assert.Contains("64 at component 30", component.PaletteRefusal, StringComparison.Ordinal);
        Assert.False(length.HasPalette);
        Assert.Contains("776 bytes", length.PaletteRefusal, StringComparison.Ordinal);

        var note = ClassicMeshPreviewSource.DaggerfallCompanionsAbsentNote(_root, component.PaletteRefusal);
        Assert.StartsWith("untextured: no ART_PAL.COL beside the mesh archive in " + _root, note, StringComparison.Ordinal);
        Assert.EndsWith("PAL.RAW does not read: " + component.PaletteRefusal, note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The notes: with neither palette the absent note names both ART_PAL.COL and PAL.RAW (near miss, the base: it named
    ///     ART_PAL.COL alone), and the PAL.RAW note names the file and the directory and never PAL.PAL.
    /// </summary>
    [Fact]
    public void TheNotes_NameBothPalettes_AndThePalRawChoice()
    {
        var absent = ClassicMeshPreviewSource.DaggerfallCompanionsAbsentNote(_root);
        Assert.StartsWith("untextured", absent, StringComparison.Ordinal);
        Assert.Contains("ART_PAL.COL", absent, StringComparison.Ordinal);
        Assert.Contains("PAL.RAW", absent, StringComparison.Ordinal);
        Assert.EndsWith(_root, absent, StringComparison.Ordinal);

        var raw = ClassicMeshPreviewSource.DaggerfallPalRawNote(_root);
        Assert.StartsWith("palette PAL.RAW: no ART_PAL.COL beside the mesh archive in " + _root, raw,
            StringComparison.Ordinal);
        Assert.DoesNotContain("PAL.PAL", raw, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A folder holding TEXTURE.112 (record 0 is 2 x 2, indices 9, 8, 7, 6) and the given palette files.
    /// </summary>
    private string Folder(string name, params (string Name, byte[] Bytes)[] palettes)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        var (texture, _) = XnGineTestTextureBuilder.TextureFile("test set",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[9, 8, 7, 6]]));
        File.WriteAllBytes(Path.Combine(folder, "TEXTURE.112"), texture);
        foreach (var (file, bytes) in palettes)
        {
            File.WriteAllBytes(Path.Combine(folder, file), bytes);
        }

        return folder;
    }

    /// <summary>The indices as opaque RGBA through a palette: 6-bit components widened, full-range ones as stored.</summary>
    private static byte[] Expected(byte[] rgb768, bool sixBit, params byte[] indices)
    {
        var rgba = new byte[indices.Length * 4];
        for (var i = 0; i < indices.Length; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                var stored = rgb768[indices[i] * 3 + c];
                rgba[i * 4 + c] = sixBit ? XnGineTextureTestSupport.Expand6(stored) : stored;
            }

            rgba[i * 4 + 3] = 255;
        }

        return rgba;
    }
}
