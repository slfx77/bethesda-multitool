using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Retail authority for the Fallout 3 / New Vegas moon (FNV-SKYFX A2, A5, A6; docs/formats/
///     fnv-moon-and-fog-by-blend-class-20261028.md): the masters' moon GMSTs and what they give the recovered
///     visibility envelope, and the shipped masser_full.dds halo the additive, exponent-free draw rests on. The masters
///     are the installed ones (<see cref="RealAssetPaths.Masters" />: Fallout 3 GOTY and New Vegas 1.4 from Steam); the
///     texture is the New Vegas Steam build's (<see cref="BuildDataFixtures.NewVegasPc" />, Fallout - Textures2.bsa).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutMoonRetailTests
{
    /// <summary>The shipped masters' moon GMSTs (A2), against the executable's static defaults (94, 55, 45).</summary>
    [Theory]
    [InlineData("FalloutNV.esm")]
    [InlineData("Fallout3.esm")]
    public async Task ShippedMasters_CarryTheMoonGmstsAndTheirVisibilityTable(string master)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = master == "FalloutNV.esm" ? RealAssetPaths.Masters.FalloutNv() : RealAssetPaths.Masters.Fallout3();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(master));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var settings = GameSettingRegistry.BuildIndex(loaded.Records.GameSettings);

        var size = settings["iMasserSize"].IntValue;
        var secundaSize = settings["iSecundaSize"].IntValue;
        var fadeStart = settings["fMasserAngleFadeStart"].FloatValue;
        var fadeEnd = settings["fMasserAngleFadeEnd"].FloatValue;
        var speed = settings.TryGetValue("fMasserSpeed", out var speedSetting) ? speedSetting.FloatValue : null;

        Assert.Equal(85, size);
        Assert.Equal(240, secundaSize);
        Assert.Equal(35f, fadeStart);
        Assert.Equal(20f, fadeEnd);
        // Near miss: the executable's static defaults are not what the game draws with.
        Assert.NotEqual(94, size);
        Assert.NotEqual(55f, fadeStart);
        Assert.NotEqual(45f, fadeEnd);

        var profile = SkyMoonProfile.ForGame(master == "FalloutNV.esm"
            ? BethesdaGame.FalloutNewVegas
            : BethesdaGame.Fallout3);
        Assert.Equal(85f / 512f, profile.HalfSizeFractionFromGmst(size, null)!.Value, 7);
        // theta = 90 + 15 h: 19:00 culled, 20:00 and 04:00 fading at 2/3, 03:00 fully drawn (the verifier's table).
        Assert.Equal(0f, profile.RotatedArmDiscFade(false, 19f, 0f, speed, fadeStart, fadeEnd), 4);
        Assert.Equal(2f / 3f, profile.RotatedArmDiscFade(false, 20f, 0f, speed, fadeStart, fadeEnd), 4);
        Assert.Equal(1f, profile.RotatedArmDiscFade(false, 3f, 0f, speed, fadeStart, fadeEnd), 4);
        Assert.Equal(2f / 3f, profile.RotatedArmDiscFade(false, 4f, 0f, speed, fadeStart, fadeEnd), 4);
        // Near miss: the 55 / 45 fallback, the refuted "03:00 draws no moon".
        Assert.Equal(0f, profile.RotatedArmDiscFade(false, 3f, 0f, speed, 55f, 45f), 4);
    }

    /// <summary>
    ///     masser_full.dds is 512 x 512 DXT5 with 10,281 texels at alpha 255, 154,596 with 0 &lt; alpha &lt; 255 and none
    ///     with rgb 0 under the format's truncating interpolation, the verifier's decode (A2), whose halo the 2.2
    ///     exponent cut to 0.356 of the light the engine adds there (A5). BMT's own decoder rounds the DXT5 interpolants
    ///     ((8 - i) a0 + (i - 1) a1 + 3) / 7, so 1,013 halo texels become opaque and its halo carries 0.327 under the
    ///     exponent (review D13: each decode is pinned on its own figures). INV_SRC_ALPHA over the night sky
    ///     (5, 8, 18) / 255 moves more than 80% of the halo texels by at least one code in either decode (87.12% and
    ///     83.79%): the share, not the count, is pinned.
    /// </summary>
    [Fact]
    public void MasserFull_HaloCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var fixture = BuildDataFixtures.Read(BuildDataFixtures.NewVegasPcData + "/textures/sky/masser_full.dds");
        var data = fixture.Data;
        Assert.True(data.AsSpan(84, 4).SequenceEqual("DXT5"u8), "masser_full.dds is not DXT5: " + fixture.Provenance);

        var stored = Census(DecodeTruncating(data, 512, 512));
        Assert.Equal(10_281, stored.Opaque);
        Assert.Equal(154_596, stored.Halo);
        Assert.Equal(0, stored.Black);
        Assert.InRange(stored.ExponentRatio, 0.354, 0.358);
        Assert.True(stored.InverseMoved > 0.80 * stored.Halo, $"INV_SRC_ALPHA moved {stored.InverseMoved} of {stored.Halo}.");

        var decoded = DdsTextureDecoder.Decode(data);
        Assert.NotNull(decoded);
        Assert.Equal(512, decoded.Width);
        Assert.Equal(512, decoded.Height);
        var bmt = Census(decoded.Pixels);
        Assert.Equal(11_294, bmt.Opaque);
        Assert.Equal(153_583, bmt.Halo);
        Assert.Equal(0, bmt.Black);
        Assert.InRange(bmt.ExponentRatio, 0.3255, 0.3295);
        Assert.True(bmt.InverseMoved > 0.80 * bmt.Halo, $"INV_SRC_ALPHA moved {bmt.InverseMoved} of {bmt.Halo}.");
    }

    /// <summary>The halo census of one decode (RGBA8, row major): counts, the exponent's luma ratio, INV_SRC_ALPHA moves.</summary>
    private static (int Opaque, int Halo, int Black, double ExponentRatio, int InverseMoved) Census(byte[] pixels)
    {
        var night = new Vector3(5f, 8f, 18f) / 255f;
        double linearLuma = 0, exponentLuma = 0;
        int opaque = 0, halo = 0, black = 0, moved = 0;
        for (var i = 0; i < pixels.Length / 4; i++)
        {
            var a = pixels[(i * 4) + 3];
            if (pixels[i * 4] == 0 && pixels[(i * 4) + 1] == 0 && pixels[(i * 4) + 2] == 0)
            {
                black++;
            }

            if (a == 255)
            {
                opaque++;
                continue;
            }

            if (a == 0)
            {
                continue;
            }

            halo++;
            var rgb = new Vector3(pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2]) / 255f;
            var alpha = a / 255f;
            var luma = (0.2126 * rgb.X) + (0.7152 * rgb.Y) + (0.0722 * rgb.Z);
            linearLuma += luma * alpha;
            exponentLuma += luma * Math.Pow(alpha, 2.2);
            if (Quantize(night + (rgb * alpha)) != Quantize((night * (1f - alpha)) + (rgb * alpha)))
            {
                moved++;
            }
        }

        return (opaque, halo, black, exponentLuma / linearLuma, moved);
    }

    /// <summary>Level-0 DXT5 by the format's truncating interpolation and bit-replicated 565, as the verifier decoded it.</summary>
    private static byte[] DecodeTruncating(byte[] data, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        Span<int> alphaPalette = stackalloc int[8];
        Span<int> colorPalette = stackalloc int[12];
        var offset = 128;
        for (var blockY = 0; blockY < height / 4; blockY++)
        {
            for (var blockX = 0; blockX < width / 4; blockX++, offset += 16)
            {
                int a0 = data[offset], a1 = data[offset + 1];
                alphaPalette[0] = a0;
                alphaPalette[1] = a1;
                if (a0 > a1)
                {
                    for (var i = 1; i <= 6; i++)
                    {
                        alphaPalette[i + 1] = (((7 - i) * a0) + (i * a1)) / 7;
                    }
                }
                else
                {
                    for (var i = 1; i <= 4; i++)
                    {
                        alphaPalette[i + 1] = (((5 - i) * a0) + (i * a1)) / 5;
                    }

                    alphaPalette[6] = 0;
                    alphaPalette[7] = 255;
                }

                ulong alphaBits = 0;
                for (var b = 0; b < 6; b++)
                {
                    alphaBits |= (ulong)data[offset + 2 + b] << (8 * b);
                }

                Expand565(data[offset + 8] | (data[offset + 9] << 8), colorPalette[..3]);
                Expand565(data[offset + 10] | (data[offset + 11] << 8), colorPalette.Slice(3, 3));
                for (var channel = 0; channel < 3; channel++)
                {
                    colorPalette[6 + channel] = ((2 * colorPalette[channel]) + colorPalette[3 + channel]) / 3;
                    colorPalette[9 + channel] = (colorPalette[channel] + (2 * colorPalette[3 + channel])) / 3;
                }

                var colorBits = (uint)(data[offset + 12] | (data[offset + 13] << 8) | (data[offset + 14] << 16) |
                                       (data[offset + 15] << 24));
                for (var texel = 0; texel < 16; texel++)
                {
                    var target = ((((blockY * 4) + (texel / 4)) * width) + (blockX * 4) + (texel % 4)) * 4;
                    var colorIndex = (int)((colorBits >> (2 * texel)) & 3);
                    for (var channel = 0; channel < 3; channel++)
                    {
                        pixels[target + channel] = (byte)colorPalette[(colorIndex * 3) + channel];
                    }

                    pixels[target + 3] = (byte)alphaPalette[(int)((alphaBits >> (3 * texel)) & 7)];
                }
            }
        }

        return pixels;
    }

    private static void Expand565(int color, Span<int> rgb)
    {
        var r = (color >> 11) & 31;
        var g = (color >> 5) & 63;
        var b = color & 31;
        rgb[0] = (r << 3) | (r >> 2);
        rgb[1] = (g << 2) | (g >> 4);
        rgb[2] = (b << 3) | (b >> 2);
    }

    private static (int R, int G, int B) Quantize(Vector3 value)
    {
        var clamped = Vector3.Clamp(value, Vector3.Zero, Vector3.One) * 255f;
        return ((int)MathF.Round(clamped.X), (int)MathF.Round(clamped.Y), (int)MathF.Round(clamped.Z));
    }
}
