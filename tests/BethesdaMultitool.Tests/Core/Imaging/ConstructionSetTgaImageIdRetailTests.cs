using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     TGA-IDFIELD (opt-in, RUN_BUCKET_B=1) on the staged corpus builds of the Elder Scrolls Construction Set, each
///     resolved through <see cref="RealAssetPaths.SampleDirectory" />, never an extracted tree. Each disc's Data Files
///     holds 3,420 .tga files, 75 of them with an image ID field, all in Textures, all uncompressed 24-bit with the
///     origin bottom left and nothing after the pixels (counted on 2026-11-30 by
///     TestOutput/matrix-plan-20261116/TGA-IDFIELD/tools/tga_id_census.py and tga_id_means.py, read-only Python,
///     independently of BMT). Build 69 drew them with the ID field read as pixels: the Guar purple and green where its
///     files are tan (look 111, part cs-anim).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ConstructionSetTgaImageIdRetailTests
{
    /// <summary>
    ///     The Guar's textures with an image ID field and two without, with the mean red, green and blue of their
    ///     stored pixels read at byte 18 plus the ID length (tga_id_means.py; the same on both discs).
    /// </summary>
    private static readonly (string Name, int IdLength, double Red, double Green, double Blue)[] GuarTextures =
    [
        ("TX_Guar_Body.tga", 16, 158.079, 122.823, 92.512),
        ("TX_Guar_back.tga", 16, 149.604, 114.088, 85.377),
        ("TX_Guar_Limb2.tga", 17, 144.824, 106.510, 73.416),
        ("TX_Guar_belly.tga", 17, 128.365, 107.248, 77.419),
        ("TX_Guar_rugosity.tga", 20, 136.216, 111.129, 87.622),
        ("TX_Guar_Limb.tga", 0, 154.249, 113.196, 78.011),
        ("TX_Guar_foot.tga", 0, 136.860, 105.892, 76.714)
    ];

    /// <summary>
    ///     Each Guar texture resolves, through the native viewer's resolver over the disc's Data Files (the route of
    ///     the Explore > Assets preview and tiles), to a level 0 whose mean color is within one level of the stored
    ///     pixels' on every channel: TX_Guar_Body.tga tan, 158, 123, 93. Near miss: build 69 drew the body 123, 93,
    ///     158 (purple) and Limb2 73, 145, 107 (green), the pixels read from byte 18 (the field read as pixels), 35 or
    ///     more levels away on a channel. The two files without an ID field are controls that draw right before and
    ///     after.
    /// </summary>
    /// <param name="dataFiles">The disc's Data Files folder under Sample.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-4-18, PC - Final)\Data Files")]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-9-9, PC - Final)\Data Files")]
    public void TheGuarTexturesDrawTheirStoredColors(string dataFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(dataFiles);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(dataFiles));
        var textures = Path.Combine(folder!, "Textures");
        Assert.SkipWhen(!Directory.Exists(textures), RealAssetPaths.SkipMessage(textures));

        using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder!]));
        var failures = new List<string>();
        foreach (var (name, idLength, red, green, blue) in GuarTextures)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var file = Path.Combine(textures, name);
            Assert.True(File.Exists(file), file + " is missing");
            Assert.Equal(idLength, FirstByte(file));

            var request = @"textures\" + name;
            var texture = resolver.GetTexture(request);
            if (texture is null || texture.Derivation != "authored-image:TGA")
            {
                failures.Add(name + (texture is null ? ": null" : ": derivation " + texture.Derivation));
            }
            else
            {
                var (r, g, b) = MeanRgb(texture.MipLevels[0].Bytes.Span);
                if (Math.Abs(r - red) > 1 || Math.Abs(g - green) > 1 || Math.Abs(b - blue) > 1)
                {
                    failures.Add($"{name}: mean {r:F1}, {g:F1}, {b:F1}, stored {red:F1}, {green:F1}, {blue:F1}");
                }
            }

            resolver.Release(request);
        }

        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    ///     Every .tga under the disc's Data Files with an image ID field decodes to exactly its stored pixels, read by
    ///     this test's own reader (uncompressed 24-bit, origin bottom left: rows reversed, B G R to R G B, opaque) at
    ///     byte 18 plus the ID length; the 75 files counted, 70 of them with a length that is no multiple of 3 (which
    ///     turned the hues) and 5 with one (which moved the picture). The reader fails a file of any other shape
    ///     instead of guessing. Near miss: the pixels read from byte 18, as build 69's decode read them, match none of
    ///     the 75 (the closest, TX_Creature_Clannfear_06.tga, differs in 3,035 of its 3,072 bytes;
    ///     tga_id_shift_check.py).
    /// </summary>
    /// <param name="dataFiles">The disc's Data Files folder under Sample.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-4-18, PC - Final)\Data Files")]
    [InlineData(@"Builds\The Elder Scrolls Construction Set (2002-9-9, PC - Final)\Data Files")]
    public void EveryTgaWithAnImageIdFieldDecodesToItsStoredPixels(string dataFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(dataFiles);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(dataFiles));

        var withId = 0;
        var turned = 0;
        var failures = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder!, "*.tga", SearchOption.AllDirectories)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            if (FirstByte(file) is not > 0)
            {
                continue;
            }

            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 18)
            {
                failures.Add(Path.GetRelativePath(folder!, file) + ": shorter than a TGA header");
                continue;
            }

            withId++;
            if (bytes[0] % 3 != 0)
            {
                turned++;
            }

            var relative = Path.GetRelativePath(folder!, file);
            if (StoredPixels(bytes) is not { } stored)
            {
                failures.Add(relative + ": not an uncompressed 24-bit bottom-left TGA");
                continue;
            }

            var texture = StandardImageDecoder.Decode(bytes, file);
            if ((texture.Width, texture.Height) != (stored.Width, stored.Height) ||
                !texture.Pixels.AsSpan().SequenceEqual(stored.Rgba))
            {
                failures.Add(relative + ": decoded pixels differ from the stored ones");
            }
        }

        Assert.True(failures.Count == 0,
            $"{failures.Count} of {withId}: " + string.Join("; ", failures.Take(20)));
        Assert.Equal(75, withId);
        Assert.Equal(70, turned);
    }

    /// <summary>A file's first byte (a TGA's ID length), or null when it is empty.</summary>
    private static int? FirstByte(string file)
    {
        using var stream = File.OpenRead(file);
        var value = stream.ReadByte();
        return value < 0 ? null : value;
    }

    /// <summary>The mean red, green and blue of RGBA pixels.</summary>
    private static (double Red, double Green, double Blue) MeanRgb(ReadOnlySpan<byte> rgba)
    {
        long red = 0, green = 0, blue = 0;
        for (var i = 0; i + 3 < rgba.Length; i += 4)
        {
            red += rgba[i];
            green += rgba[i + 1];
            blue += rgba[i + 2];
        }

        var count = rgba.Length / 4.0;
        return (red / count, green / count, blue / count);
    }

    /// <summary>
    ///     The stored pixels of an uncompressed 24-bit true-color TGA with no color map and the origin bottom left, as
    ///     RGBA rows top first, read at byte 18 plus the ID length; null for any other shape or a short file.
    /// </summary>
    private static (int Width, int Height, byte[] Rgba)? StoredPixels(byte[] bytes)
    {
        if (bytes[1] != 0 || bytes[2] != 2 || bytes[16] != 24 || (bytes[17] & 0x30) != 0)
        {
            return null;
        }

        int width = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(12));
        int height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(14));
        var start = 18 + bytes[0];
        if (width == 0 || height == 0 || bytes.Length < start + width * height * 3)
        {
            return null;
        }

        var rgba = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            var storedRow = height - 1 - row;
            for (var column = 0; column < width; column++)
            {
                var from = start + (storedRow * width + column) * 3;
                var to = (row * width + column) * 4;
                rgba[to] = bytes[from + 2];
                rgba[to + 1] = bytes[from + 1];
                rgba[to + 2] = bytes[from];
                rgba[to + 3] = 255;
            }
        }

        return (width, height, rgba);
    }
}
