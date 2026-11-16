using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile atlases cut into sprite frames, over the three staged
///     JARs and the China 2007-9-10 <c>Unpacked</c> folder.
/// </summary>
/// <remarks>
///     Every number is Measured by the design's own Python walker of the same JAR bytes, not by the running game
///     (<c>TestOutput/mobile-20261111/OBL-ATLAS/design/measure/out/frames-20261116.txt</c>, byte-identical to the
///     November 12 output <c>frames.txt</c>): R1's rows are its TOTALS lines 24, 50 and 90 (the atlases from lines 2, 28
///     and 54, the paired atlases from the per-atlas lines 55 to 89); R2 and R3 are lines 91 to 102. The SHA-256 pins
///     were computed with that script's own PNG decoder (palette plus tRNS), not with BMT's Magick.NET
///     <see cref="PngImageDecoder" />; the hash covers the RGBA with every alpha-0 pixel written as 0, 0, 0, 0, so only
///     the RGB a decoder keeps under alpha 0 is normalized away. A mismatch at the first run is examined as a decoder
///     difference before any pin changes.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileAtlasSpriteRetailTests
{
    private const string English = "2006-7-14";

    private const string China0910 = "2007-9-10";

    private const string Empguard = "oh_empguard.cml";

    /// <summary>Frame 0 of oh_empguard.cml, paired (frames-20261116.txt line 94).</summary>
    private const string PairedFrame0Sha = "1C5ECE7243DBF6CB455091F5BE87CB4970012492B1DD23ED87AB0C3211FC6659";

    /// <summary>Frame 0 cut from the stored sheet (line 97).</summary>
    private const string PlainFrame0Sha = "52449BE80EB1B1277BB934A373F6BEB01CB40C9847A425D67A34843EB3607E43";

    /// <summary>The first mirrored frame, paired (line 100).</summary>
    private const string MirroredPairedSha = "3C29D8BCBF83BFD0A0B619893CB30B924E73C3B4C6BC712F1928991E58A58A4A";

    /// <summary>Its rectangle not flipped, cut from the paired sheet (line 101).</summary>
    private const string UnflippedPairedSha = "E2BAF4512032580B23624268F03CC6C2AC16347A73AA1B362B16D866F620F755";

    /// <summary>Its rectangle not flipped, cut from the stored sheet (line 102).</summary>
    private const string UnflippedStoredSha = "C22DFC51FC9C9D15B0D6F5CA2655A081ED33FE6CBE7436623461E00FC8FD354C";

    /// <summary>The build, then atlases, entries, sprites, stored frames, frames cut and atlases with paired entries.</summary>
    public static TheoryData<string, int, int, int, int, int, int> Builds() => new()
    {
        { English, 21, 48, 513, 612, 619, 0 },
        { "2007-9-20", 21, 48, 513, 612, 619, 0 },
        { China0910, 31, 103, 745, 1_407, 1_417, 14 }
    };

    /// <summary>
    ///     R1. Every atlas of each JAR decodes through the sprite pipeline into the measured number of frames, with the
    ///     reader's own entry, sprite and stored-frame totals as controls. Near misses: drawing <c>/4.png</c> fails every
    ///     build (a missing sheet); dropping whole-image entries gives 612, 612 and 1,407; pairs ignored gives 0 paired
    ///     atlases in 2007-9-10.
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public void EveryAtlas_CutsIntoTheMeasuredFrames(string build, int atlases, int entries, int sprites,
        int storedFrames, int cutFrames, int pairedAtlases)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(build);
        var found = new List<(string Path, byte[] Bytes)>();
        using (var reader = ArchiveReader.Open(jar))
        {
            foreach (var entry in reader.ListFiles())
            {
                if (entry.FullPath.EndsWith(".cml", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add((entry.FullPath, reader.Extract(entry)));
                }
            }
        }

        var entryTotal = 0;
        var spriteTotal = 0;
        var storedTotal = 0;
        var cutTotal = 0;
        var paired = 0;
        foreach (var (path, bytes) in found)
        {
            var atlas = OblivionMobileAtlas.Parse(bytes, path);
            entryTotal += atlas.Sheets.Count;
            spriteTotal += atlas.SpriteCount;
            storedTotal += atlas.FrameCount;
            var decoded = SpriteRenderPipeline.Decode(jar, path);
            Assert.Equal(ClassicSpriteGame.OblivionMobile, decoded.Game);
            cutTotal += decoded.Frames.Count;
            if (decoded.PaletteSource.StartsWith("embedded (PNG sheets; palette pairs applied", StringComparison.Ordinal))
            {
                paired++;
            }
        }

        Assert.Equal((atlases, entries, sprites, storedFrames, cutFrames, pairedAtlases),
            (found.Count, entryTotal, spriteTotal, storedTotal, cutTotal, paired));
    }

    /// <summary>
    ///     R2. China 2007-9-10 oh_empguard.cml draws the game's colors: its frames are cut through entry 0's four pairs,
    ///     the mirrored frame is flipped, and 44 of its 50 frames differ from the same frames cut from the stored sheets.
    ///     The control cut is the test's own (pixel (c, r) from (sx + c, sy + r), or (sx + w - 1 - c, sy + r) when
    ///     mirrored, transparent past the edge). Near misses: pairs not applied gives frame 0 the plain hash and 0
    ///     differing frames; no flip gives the mirrored frame the second control's hash (E2BAF451...), pairs and flip both
    ///     missing give it the stored control's (C22DFC51...).
    /// </summary>
    [Fact]
    public void China0910_Empguard_DrawsTheGameColors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(China0910);

        var decoded = SpriteRenderPipeline.Decode(jar, Empguard);

        Assert.Equal(50, decoded.Frames.Count);
        var first = decoded.Frames[0];
        Assert.Equal("e00_s000_id002_f00", first.Label);
        Assert.Equal((42, 48), (first.Texture.Width, first.Texture.Height));
        Assert.Equal((0, 0), (first.XOffset, first.YOffset));
        Assert.Equal("/c4.png with 4 palette pair(s) applied", first.PaletteSource);
        Assert.Equal("embedded (PNG sheets; palette pairs applied to 1 of 2 entries)", decoded.PaletteSource);
        Assert.Equal(PairedFrame0Sha, NormalizedSha(first.Texture.Pixels));
        var mirrored = Assert.Single(decoded.Frames,
            static frame => string.Equals(frame.Label, "e00_s002_id003_f00", StringComparison.Ordinal));
        Assert.Equal(MirroredPairedSha, NormalizedSha(mirrored.Texture.Pixels));

        byte[] atlasBytes;
        byte[] c4;
        byte[] ts5;
        using (var reader = ArchiveReader.Open(jar))
        {
            atlasBytes = ReadEntry(reader, Empguard);
            c4 = ReadEntry(reader, "c4.png");
            ts5 = ReadEntry(reader, "ts5.png");
        }

        var atlas = OblivionMobileAtlas.Parse(atlasBytes, Empguard);
        var storedSheets = new Dictionary<string, DecodedTexture>(StringComparer.Ordinal)
        {
            ["/c4.png"] = PngImageDecoder.Decode(c4),
            ["/ts5.png"] = PngImageDecoder.Decode(ts5)
        };
        var control = new List<byte[]>();
        foreach (var entry in atlas.Sheets)
        {
            foreach (var sprite in entry.Sprites)
            {
                foreach (var frame in sprite.Frames)
                {
                    control.Add(CutBox(storedSheets[entry.Path], frame, frame.Mirror));
                }
            }
        }

        Assert.Equal(50, control.Count);
        Assert.Equal(PlainFrame0Sha, NormalizedSha(control[0]));
        var rect = atlas.Sheets[0].Sprites[2].Frames[0];
        Assert.True(rect.Mirror);
        Assert.Equal((0, 0, 42, 48), ((int)rect.SourceX, (int)rect.SourceY, (int)rect.Width, (int)rect.Height));
        Assert.Equal(UnflippedStoredSha, NormalizedSha(CutBox(storedSheets["/c4.png"], rect, mirror: false)));
        var pairedSheet = PngImageDecoder.Decode(atlas.Sheets[0].ApplyPalettePairs(c4));
        Assert.Equal(UnflippedPairedSha, NormalizedSha(CutBox(pairedSheet, rect, mirror: false)));

        var differing = 0;
        for (var index = 0; index < control.Count; index++)
        {
            if (!decoded.Frames[index].Texture.Pixels.AsSpan().SequenceEqual(control[index]))
            {
                differing++;
            }
        }

        Assert.Equal(44, differing);
    }

    /// <summary>
    ///     R3. The loose China 2007-9-10 folder and Explore &gt; Assets over the JAR give the same frames as the JAR's
    ///     command-line route: 50 frames, frame 0 with R2's paired hash, the Assets node a sprite whose tile reports the
    ///     first frame's 42 x 48 and 50 frames. Near misses: a loose route that looks for sheets elsewhere fails; Assets
    ///     keeping .cml as a Map gives no frames.
    /// </summary>
    [Fact]
    public void China0910_Empguard_LooseFolderAndAssetsAgreeWithTheJar()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionMobileChinaRoot(China0910);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Oblivion mobile China 2007-9-10 folder"));
        var jar = Jar(China0910);

        var loose = SpriteRenderPipeline.Decode(Path.Combine(root, Empguard), null);

        Assert.Equal(50, loose.Frames.Count);
        Assert.Equal(PairedFrame0Sha, NormalizedSha(loose.Frames[0].Texture.Pixels));

        using var session = AssetBrowseSession.OpenArchive(jar, cancellationToken: TestContext.Current.CancellationToken);
        var node = Assert.Single(AssetTreeWalk.Leaves(session.Root),
            static leaf => string.Equals(leaf.Name, Empguard, StringComparison.Ordinal));
        Assert.Equal(AssetNodeKind.Sprite, node.Kind);
        var frames = AssetImageDecoding.TryDecodeFrames(session, node);
        Assert.NotNull(frames);
        Assert.Equal(50, frames.Count);
        Assert.Equal(PairedFrame0Sha, NormalizedSha(frames[0].Rgba));
        var tile = AssetThumbnailSource.Render(session, node, 64, null, null, 1, TestContext.Current.CancellationToken);
        Assert.Equal(new AssetImageInfo(42, 48, 50), tile.ImageInfo);
    }

    /// <summary>The build's JAR; skips when it is not staged.</summary>
    private static string Jar(string build)
    {
        var jar = string.Equals(build, English, StringComparison.Ordinal)
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(build);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {build} JAR"));
        return jar;
    }

    /// <summary>One entry of the JAR by its name at the JAR root.</summary>
    private static byte[] ReadEntry(ArchiveHandle reader, string name)
    {
        var bytes = reader.ReadFile(name);
        Assert.NotNull(bytes);
        return bytes;
    }

    /// <summary>The test's own cut of one frame box (see R2), independent of the code under test.</summary>
    private static byte[] CutBox(DecodedTexture sheet, OblivionMobileFrame frame, bool mirror)
    {
        var rgba = new byte[frame.Width * frame.Height * 4];
        for (var row = 0; row < frame.Height; row++)
        {
            for (var column = 0; column < frame.Width; column++)
            {
                var x = mirror ? frame.SourceX + frame.Width - 1 - column : frame.SourceX + column;
                var y = frame.SourceY + row;
                if (x < sheet.Width && y < sheet.Height)
                {
                    Array.Copy(sheet.Pixels, (y * sheet.Width + x) * 4, rgba, (row * frame.Width + column) * 4, 4);
                }
            }
        }

        return rgba;
    }

    /// <summary>The SHA-256 of RGBA with every alpha-0 pixel written as 0, 0, 0, 0, in upper-case hex.</summary>
    private static string NormalizedSha(byte[] rgba)
    {
        var copy = (byte[])rgba.Clone();
        for (var offset = 0; offset + 3 < copy.Length; offset += 4)
        {
            if (copy[offset + 3] == 0)
            {
                copy[offset] = 0;
                copy[offset + 1] = 0;
                copy[offset + 2] = 0;
            }
        }

        return Convert.ToHexString(SHA256.HashData(copy));
    }
}
