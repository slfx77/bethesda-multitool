using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     SETTINGS-SKY slice B1, on the one sky decode path that remains (the zone reader's <c>ShadowkeyMesh</c> skin): a
///     counted sky record carrying a smooth 256 x 256 0x0RGB gradient, read through the real zone reader, is a 256 x 256
///     image whose pixels equal the stored words with each nibble times 17 (decoded here by
///     <see cref="ShadowkeySkyEncoding" />, not by the reader), every word with a clear top nibble, and smooth by the
///     horizontal measure. Control in the same run: the same stored bytes read the retired legacy way (by definition
///     512 x 256 indices through the zone palette) measure far rougher. A check on the measure itself: 8-bit indices
///     read as words do not keep the top nibble clear, so the pin is not met by any input; the discriminating control
///     on real data is the retail <c>.ztx</c> banks, with the pins on the retail skies, in
///     <c>ShadowkeySkyEncodingRetailTests</c>.
/// </summary>
public sealed class ShadowkeySkyEncodingTests
{
    private const int Side = 256;

    [Fact]
    public void ASmoothSky_ReadsAs256SquareRgb444_AndTheLegacyReadingDoesNot()
    {
        var texels = Gradient();
        var files = new ShadowkeyTestBuilder.Zone
        {
            Sky = new ShadowkeyTestBuilder.Record
            {
                Positions = ShadowkeyTestBuilder.GoldenFrame0,
                Uvs = ShadowkeyTestBuilder.GoldenUvs,
                Faces = ShadowkeyTestBuilder.GoldenFaces,
                Width = Side,
                Height = Side,
                Texels = texels
            }.Build()
        }.Build();

        var document = ReadZone(files).Document;

        var image = document.Images.Single(static i => i.Source?.Container == ShadowkeyModelImages.SkinContainer);
        var source = image.Source!;
        Assert.Equal(Side, source.Descriptor.Width);
        Assert.Equal(Side, source.Descriptor.Height);
        var stored = source.Original!.CopyContent();
        Assert.Equal(Side * Side * 2, stored.Length);
        var png = StandardPng(image);
        Assert.Equal(3, png.ColorType);
        var rgba = png.Rgba();
        Assert.Equal(ShadowkeySkyEncoding.Rgb444ToRgba(stored), rgba);
        Assert.Equal((Side * Side, Side * Side), ShadowkeySkyEncoding.TopNibbleClear(stored));
        var smooth = ShadowkeySkyEncoding.HorizontalMean(rgba, Side, Side);
        Assert.True(smooth <= ShadowkeySkyEncoding.SmoothBound, $"the 0x0RGB reading measures {smooth}");

        // Control: the legacy viewer's reading of the same bytes.
        var legacy = ShadowkeySkyEncoding.LegacyRgba(stored, files["testzone.pal"]);
        var rough = ShadowkeySkyEncoding.HorizontalMean(legacy, ShadowkeySkyEncoding.LegacyWidth,
            ShadowkeySkyEncoding.LegacyHeight);
        Assert.True(rough >= ShadowkeySkyEncoding.LegacyFloor, $"the legacy reading measures {rough}");

        // The measure itself: 8-bit indices (every byte from 16 up) read as words fail the top-nibble pin.
        var indices = Enumerable.Range(0, Side * Side * 2).Select(static i => (byte)(16 + i % 240)).ToArray();
        var (clear, words) = ShadowkeySkyEncoding.TopNibbleClear(indices);
        Assert.True(clear < words, $"{clear} of {words} index words have a clear top nibble");
    }

    /// <summary>
    ///     A smooth 0x0RGB gradient, top row first: red steps with x every 16 texels, green with y every 16, blue fixed
    ///     at 8, so adjacent texels differ by at most one nibble step and the skin holds 256 colors (the indexed PNG every
    ///     retail sky gets, not the truecolor fallback above 256).
    /// </summary>
    private static ushort[] Gradient()
    {
        var texels = new ushort[Side * Side];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                texels[y * Side + x] = (ushort)(((x >> 4) << 8) | ((y >> 4) << 4) | 0x8);
            }
        }

        return texels;
    }
}
