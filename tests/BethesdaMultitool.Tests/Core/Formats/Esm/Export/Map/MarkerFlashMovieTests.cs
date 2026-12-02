// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Png;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

public sealed class MarkerFlashMovieTests
{
    // Authored for this test: square (-16,0) to (48,64), a red-to-blue radial gradient centered at (16,32),
    // and an ExportAssets tag linking shape 1 directly as OffCenter.
    private static byte[] Movie() => Convert.FromHexString(
        "465753084F0000004781800200000101002808010047818002000112A500801C82000200FF0000" +
        "FFFF0000FFFF001014D801D840D940D8C0D9C0000E0E010001004F666643656E7465720040000000");

    [Fact]
    public void DrawsAuthoredColorsAndKeepsTheRegisteredOriginAtTheMapPoint()
    {
        var movie = MarkerFlashMovie.Read(Movie());
        Assert.Equal(64f, movie.RegisteredHalfSpan("OffCenter"));
        var png = Assert.IsType<byte[]>(movie.Render("OffCenter", halfSpan: 64f));
        var image = PngImageDecoder.Decode(png);
        Assert.Equal(132, image.Width);
        Assert.Equal(132, image.Height);
        int At(int x, int y) => (y * image.Width + x) * 4;
        Assert.Equal(0, image.Pixels[At(66, 40) + 3]);
        var center = At(82, 98);
        Assert.InRange(image.Pixels[center], (byte)245, (byte)255);
        Assert.InRange(image.Pixels[center + 2], (byte)0, (byte)10);
        Assert.Equal(255, image.Pixels[center + 3]);
        Assert.Equal(255, image.Pixels[At(54, 71) + 2]);
        var small = PngImageDecoder.Decode(Assert.IsType<byte[]>(movie.Render("OffCenter", halfSpan: 128f)));
        Assert.Equal(image.Width, small.Width);
        Assert.Equal(0, small.Pixels[At(100, 90) + 3]);
        Assert.Equal(255, image.Pixels[At(100, 90) + 3]);
        Assert.Null(movie.Render("Absent", halfSpan: 64f));
    }

    [Fact]
    public void AnInvalidMovieFallsThroughToTheNextDeclaredMovie()
    {
        var bad = Movie();
        BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(4), int.MaxValue);
        var reads = new List<string>();
        var art = new MapMarkerMovieArt(["first", "second"], path =>
        {
            reads.Add(path);
            return path == "first" ? bad : Movie();
        });
        Assert.NotNull(art.Render("OffCenter", 64f));
        Assert.Null(art.Render("Absent", 64f));
        Assert.Equal(["first", "second"], reads);
    }
}
