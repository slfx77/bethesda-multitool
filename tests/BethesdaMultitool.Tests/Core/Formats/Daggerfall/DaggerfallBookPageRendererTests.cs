using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>Indexed frames measured from the installed PC executable's original book and glyph routines.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DaggerfallBookPageRendererTests
{
    [Theory]
    [InlineData("BOK00000.TXT", 0, "48212A57056A43E9D3E542C882C2EB04AE5A131159CC4B636CF1C1B0A1D69EEC")]
    [InlineData("BOK00103.TXT", 0, "C5BBEE71A7E8C3339FFFAA801DECD820193DBFA090E45DEFE43ACEEFCD103A51")]
    [InlineData("BOK00103.TXT", 1, "945F2A1B4BD9168723736573E2C8950F884539049BC2277C5E4AAB1F1C09D416")]
    [InlineData("BOK10000.TXT", 0, "C898177CFC40ED9BAB406FB5354852D2B6A89F717F4B1AD682701E7C6E1249B5")]
    [InlineData("BOK00000.TXT", 8, "17E9379B0CF078872AE3208434943CA07C563B496D0BD6760D65E55735A98625")]
    [InlineData("BOK00108.TXT", 1, "C5036B1978AC90C1FF18E9952C924E847EC6E3EC692A14DD07D9452057CE6111")]
    [InlineData("BOK00111.TXT", 0, "EE9AE7C61B92B8F3E10AE1985E8755BBC15A5B81A0E4CC46059F81D1CEF6C61F")]
    public void RetailPageMatchesOriginalIndexedFrame(string book, int index, string expected)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var background = File.ReadAllBytes(Path.Combine(root, "BOOK00I0.IMG"));
        var fonts = new Dictionary<int, byte[]>
        {
            [2] = File.ReadAllBytes(Path.Combine(root, "FONT0001.FNT")),
            [4] = File.ReadAllBytes(Path.Combine(root, "FONT0003.FNT"))
        };
        var bytes = File.ReadAllBytes(Path.Combine(root, "BOOKS", book));
        var frame = DaggerfallBookPageRenderer.Render(bytes, index, background, fonts);
        Assert.Equal(320 * 200, frame.Length);
        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(frame)));
    }
}
