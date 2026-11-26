using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     DF1995-TEXTURES T4 (the sprite route): a Daggerfall <c>TEXTURE.nnn</c> set is drawn through ART_PAL.COL, else
///     PAL.RAW (<see cref="DaggerfallTexturePalette.FileNames" />), on all three routes that decode one: the browser's
///     bytes route (<see cref="SpriteRenderPipeline.DecodeBytes" />), Explore &gt; Assets' tile and preview
///     (<see cref="AssetImageDecoding.TryDecode" /> over an opened folder, as for the 1995 demos' ARENA2, whose TEXTURE.176
///     showed no preview) and <c>sprite render</c> / <c>sprite info</c> (<see cref="SpriteRenderPipeline.Decode" />, the
///     file beside the set). Near miss, the base: the candidates were ART_PAL.COL and PAL.COL only, so with PAL.RAW alone
///     the bytes route and the CLI threw "No palette" and Explore swallowed it (no frames). Controls: ART_PAL.COL wins
///     when present and PAL.RAW is then never asked for; PAL.PAL is never asked for at all. PAL.RAW is read by name
///     through <see cref="DaggerfallPalRaw.Parse" />: a component above 63 is refused, another length is a miss.
/// </summary>
/// <remarks>
///     TEXTURE.042 and the palettes from <see cref="XnGineTestTextureBuilder" /> (no code shared with the readers). The
///     indices hold no 0, so no index-0 rule bears on the colors. PAL.RAW's entry i is (i &amp; 63, 5i &amp; 63,
///     63 - (i &amp; 63)), widened by the restated bit replication (<see cref="XnGineTextureTestSupport.Expand6" />).
/// </remarks>
public sealed class DaggerfallTexturePalRawSpriteTests : IDisposable
{
    private static readonly byte[] Indices = [1, 2, 3, 63, 250, 251, 252, 253];

    /// <summary>The lookups a set with PAL.RAW alone asks for, in order.</summary>
    private static readonly string[] ColThenRaw =
        [DaggerfallTexturePalette.ColFileName, DaggerfallTexturePalette.RawFileName];

    /// <summary>
    ///     The lookups a set with a PAL.RAW of another length and an Arena PAL.COL asks for: the PAL.RAW is a miss, so the
    ///     walk goes on.
    /// </summary>
    private static readonly string[] ColRawThenPalCol =
        [DaggerfallTexturePalette.ColFileName, DaggerfallTexturePalette.RawFileName, "PAL.COL"];

    /// <summary>The stated palette source of a frame drawn through PAL.RAW.</summary>
    private static readonly string[] PalRawSource = [DaggerfallTexturePalette.RawFileName];

    private static readonly byte[] PalRaw =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)(i & 63), (byte)((i * 5) & 63), (byte)(63 - (i & 63))));

    private static readonly byte[] ArtPalette =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-df95-sprite-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     The bytes route with PAL.RAW alone: decodes, the source is PAL.RAW, each texel PAL.RAW's entry widened; the
    ///     lookup was asked for ART_PAL.COL first, then PAL.RAW, and never for PAL.PAL. Near miss, the base: throws.
    /// </summary>
    [Fact]
    public void DecodeBytes_PalRawAlone_DrawsTheSet()
    {
        var asked = new List<string>();
        var decoded = SpriteRenderPipeline.DecodeBytes(Texture042(), "TEXTURE.042",
            Lookup(asked, ("PAL.RAW", PalRaw), ("PAL.PAL", XnGineTestTextureBuilder.ColFile(ArtPalette))));

        Assert.Equal(DaggerfallTexturePalette.RawFileName, decoded.PaletteSource);
        var frame = Assert.Single(decoded.Frames);
        Assert.Equal(Expected(PalRaw, sixBit: true), frame.Texture.Pixels);
        Assert.Equal(ColThenRaw, asked);
    }

    /// <summary>
    ///     Control: with ART_PAL.COL in the source too it wins (its full-range entries), and PAL.RAW is never asked for,
    ///     so every build that ships ART_PAL.COL decodes exactly as before.
    /// </summary>
    [Fact]
    public void DecodeBytes_ArtPalColWinsWhenPresent()
    {
        var asked = new List<string>();
        var decoded = SpriteRenderPipeline.DecodeBytes(Texture042(), "TEXTURE.042",
            Lookup(asked, ("PAL.RAW", PalRaw), ("ART_PAL.COL", XnGineTestTextureBuilder.ColFile(ArtPalette))));

        Assert.Equal(DaggerfallTexturePalette.ColFileName, decoded.PaletteSource);
        Assert.Equal(Expected(ArtPalette, sixBit: false), Assert.Single(decoded.Frames).Texture.Pixels);
        Assert.DoesNotContain(DaggerfallTexturePalette.RawFileName, asked);
    }

    /// <summary>
    ///     Control: with a PAL.PAL alone the decode still finds no palette (the message names ART_PAL.COL and PAL.RAW) and
    ///     PAL.PAL is never asked for.
    /// </summary>
    [Fact]
    public void DecodeBytes_PalPalAlone_IsNeverAskedFor()
    {
        var asked = new List<string>();
        var error = Assert.Throws<FileNotFoundException>(() => SpriteRenderPipeline.DecodeBytes(Texture042(),
            "TEXTURE.042", Lookup(asked, ("PAL.PAL", XnGineTestTextureBuilder.ColFile(ArtPalette)))));

        Assert.Contains(DaggerfallTexturePalette.ColFileName, error.Message, StringComparison.Ordinal);
        Assert.Contains(DaggerfallTexturePalette.RawFileName, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("PAL.PAL", asked);
    }

    /// <summary>
    ///     PAL.RAW goes by name to the reader the mesh route takes (<see cref="DaggerfallPalRaw.Parse" />): a 768-byte
    ///     PAL.RAW holding a component above 63 is refused, naming the component (near miss: the raw range sniff would
    ///     have read it as an 8-bit palette and drawn the set); a PAL.RAW of another length is a miss, so the walk goes on
    ///     to the next candidate (here an Arena-form PAL.COL) instead of ending on an exception; and an explicit
    ///     <c>--palette</c> PAL.RAW of another length still fails with PAL.RAW's own reason. Near miss, the base: PAL.RAW was
    ///     no candidate, so the first throws FileNotFoundException and the second never asks for PAL.RAW.
    /// </summary>
    [Fact]
    public void PalRaw_IsReadByName_AComponentAbove63IsRefused_AndAnotherLengthIsAMiss()
    {
        var bright = (byte[])PalRaw.Clone();
        bright[30] = 200;
        var refusal = Assert.Throws<InvalidDataException>(() => SpriteRenderPipeline.DecodeBytes(Texture042(),
            "TEXTURE.042", Lookup([], ("PAL.RAW", bright))));
        Assert.Contains("200 at component 30", refusal.Message, StringComparison.Ordinal);

        var asked = new List<string>();
        var walked = SpriteRenderPipeline.DecodeBytes(Texture042(), "TEXTURE.042",
            Lookup(asked, ("PAL.RAW", new byte[767]), ("PAL.COL", XnGineTestTextureBuilder.ColFile(ArtPalette))));
        Assert.Equal("PAL.COL", walked.PaletteSource);
        Assert.Equal(ColRawThenPalCol, asked);
        Assert.Equal(Expected(ArtPalette, sixBit: false), Assert.Single(walked.Frames).Texture.Pixels);

        var texture = Path.Combine(_root, "TEXTURE.042");
        var shortRaw = Path.Combine(_root, "PAL.RAW");
        File.WriteAllBytes(texture, Texture042());
        File.WriteAllBytes(shortRaw, new byte[767]);
        var explicitRefusal = Assert.Throws<InvalidDataException>(() =>
            SpriteRenderPipeline.Decode(texture, null, palettePath: shortRaw));
        Assert.Contains("PAL.RAW is 767 bytes", explicitRefusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Explore over a folder holding the set and PAL.RAW (the demos' ARENA2 has no ART_PAL.COL): the tile's and the
    ///     preview's decode gives the frame with PAL.RAW as its stated source. And <c>sprite render</c> on the same file
    ///     resolves the PAL.RAW beside it. Near miss, the base: Explore had no frames and the CLI threw.
    /// </summary>
    [Fact]
    public void ExploreAndTheCommandLine_DrawTheSetThroughThePalRawBesideIt()
    {
        File.WriteAllBytes(Path.Combine(_root, "TEXTURE.042"), Texture042());
        File.WriteAllBytes(Path.Combine(_root, "PAL.RAW"), PalRaw);

        using (var session = AssetBrowseSession.OpenFolder(_root))
        {
            var node = session.Root.Children.Single(static n => n.Name == "TEXTURE.042");
            var decoded = AssetImageDecoding.TryDecode(session, node,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.NotNull(decoded);
            var frame = Assert.Single(decoded.Frames);
            Assert.Equal(Expected(PalRaw, sixBit: true), frame.Rgba);
            Assert.Equal(PalRawSource, decoded.PaletteSources);
        }

        var cli = SpriteRenderPipeline.Decode(Path.Combine(_root, "TEXTURE.042"), null);
        Assert.Equal(Path.Combine(_root, DaggerfallTexturePalette.RawFileName), cli.PaletteSource);
        Assert.Equal(Expected(PalRaw, sixBit: true), Assert.Single(cli.Frames).Texture.Pixels);
    }

    /// <summary>A lookup over the given files that records every name it is asked for.</summary>
    private static SpriteRenderPipeline.PaletteLookup Lookup(List<string> asked, params (string Name, byte[] Bytes)[] files)
    {
        return name =>
        {
            asked.Add(name);
            foreach (var (file, bytes) in files)
            {
                if (string.Equals(file, name, StringComparison.OrdinalIgnoreCase))
                {
                    return bytes;
                }
            }

            return null;
        };
    }

    /// <summary>TEXTURE.042: record 0, single-frame, 4 x 2, <see cref="Indices" />.</summary>
    private static byte[] Texture042()
    {
        return XnGineTestTextureBuilder.TextureFile("Test Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [Indices])).Bytes;
    }

    /// <summary>The indices as opaque RGBA: a 6-bit palette's components widened, a full-range one's as stored.</summary>
    private static byte[] Expected(byte[] rgb768, bool sixBit)
    {
        var rgba = new byte[Indices.Length * 4];
        for (var i = 0; i < Indices.Length; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                var stored = rgb768[Indices[i] * 3 + c];
                rgba[i * 4 + c] = sixBit ? XnGineTextureTestSupport.Expand6(stored) : stored;
            }

            rgba[i * 4 + 3] = 255;
        }

        return rgba;
    }
}
