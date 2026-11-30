using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>The sprite route (Explore, playback, <c>sprite render</c>, the Actors view) draws the Ghost as its tile does.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DaggerfallSpectralSpriteDecodeTests
{
    [Fact]
    public void GhostDecodesThroughTheShadeTableAndIsRefusedWithoutIt()
    {
        var root = Directory.CreateTempSubdirectory("bmt-df-ghost-sprite-");
        try
        {
            var data = DaggerfallCreatureFixture.WriteRat(root.FullName);
            var rat = File.ReadAllBytes(Path.Combine(data, "TEXTURE.255"));
            // The rat's one-row record with its second pixel set to entry 5 and the set renamed: a Ghost.
            var ghost = (byte[])rat.Clone();
            "Ghost\0"u8.CopyTo(ghost.AsSpan(2));
            ghost[^1] = 5;
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["ART_PAL.COL"] = Colors(),
                [DaggerfallSpectralTexels.ShadeFileName] = ShadeWithRowCleared(5)
            };
            byte[]? Lookup(string name) => files.GetValueOrDefault(name);

            var decoded = SpriteRenderPipeline.DecodeBytes(ghost, "TEXTURE.273", Lookup,
                ClassicSpriteGame.Daggerfall, ClassicSpriteGame.Daggerfall);
            var frame = Assert.Single(decoded.Frames);
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, frame.Texture.Pixels.AsSpan(4, 4).ToArray());
            Assert.Equal(0, frame.Texture.Pixels[3]);
            Assert.EndsWith("(" + DaggerfallSpectralTexels.Caveat + ")", frame.PaletteSource, StringComparison.Ordinal);

            // The rat keeps its palette color (entry 1): the shade applies to the two spectral sets only.
            var ratFrame = Assert.Single(SpriteRenderPipeline.DecodeBytes(rat, "TEXTURE.255", Lookup,
                ClassicSpriteGame.Daggerfall, ClassicSpriteGame.Daggerfall).Frames);
            Assert.Equal(new byte[] { 42, 161, 220, 255 }, ratFrame.Texture.Pixels.AsSpan(4, 4).ToArray());

            files.Remove(DaggerfallSpectralTexels.ShadeFileName);
            var refusal = Assert.Throws<InvalidDataException>(() => SpriteRenderPipeline.DecodeBytes(ghost,
                "TEXTURE.273", Lookup, ClassicSpriteGame.Daggerfall, ClassicSpriteGame.Daggerfall));
            Assert.Contains(DaggerfallSpectralTexels.ShadeFileName, refusal.Message, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>The spectral test's ART_PAL.COL: entry 1 blue, entry 5 the yellow the bug drew, 32 and up grey.</summary>
    private static byte[] Colors()
    {
        var colors = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteInt32LittleEndian(colors, colors.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(colors.AsSpan(4), Palette.DaggerfallColMagic);
        colors.AsSpan(8 + 32 * 3).Fill(200);
        colors[8 + 1 * 3] = 42;
        colors[8 + 1 * 3 + 1] = 161;
        colors[8 + 1 * 3 + 2] = 220;
        colors[8 + 5 * 3] = 255;
        colors[8 + 5 * 3 + 1] = 206;
        colors[8 + 5 * 3 + 2] = 90;
        return colors;
    }

    /// <summary>An identity SHADE.000 whose one row maps every entry to 0 (full darkening).</summary>
    private static byte[] ShadeWithRowCleared(int clearedRow)
    {
        var table = new byte[DaggerfallSpectralTexels.ShadeFileLength];
        for (var row = 0; row < DaggerfallSpectralTexels.ShadeRowCount; row++)
        {
            for (var entry = 0; entry < DaggerfallSpectralTexels.ShadeRowLength; entry++)
            {
                table[row * DaggerfallSpectralTexels.ShadeRowLength + entry] = row == clearedRow ? (byte)0 : (byte)entry;
            }
        }

        return table;
    }
}
