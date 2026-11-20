using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The Viewer background image's rules: the files taken, the bounds, the copy's name and the one fit. The decode
///     itself is WinRT's (App) and is looked at in the window (LOOK.md).
/// </summary>
public sealed class ViewerBackdropImageRulesTests : IDisposable
{
    private static readonly string[] RefusedNames =
    [
        "background-0123456789abcde.png", "background-0123456789abcdef0.png", "background-0123456789ABCDEF.png",
        "background-0123456789abcdeg.png", "background-0123456789abcdef.gif", "background-0123456789abcdef.PNG",
        "background-0123456789abcdef.png.exe", "..\\background-0123456789abcdef.png", "tamriel.png", "", "background-",
        "background-0123456789abcdef.png.", "CON.png", "background-0123456789abcdef.png:x"
    ];

    private static readonly byte[] Navy = [26, 26, 46, 255];
    private static readonly byte[] Opaque = [10, 20, 30, 255];
    private static readonly byte[] HalfWhite = [141, 141, 151, 255];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-viewer-backdrop-image-" + Guid.NewGuid().ToString("N"));

    /// <summary>Deletes only this test instance's temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>
    ///     A file that is not there is Missing; a GIF is Format even when present; a PNG of exactly 32 MiB is taken and
    ///     one byte more is TooLarge; an upper-case extension is taken. Near misses for the bound and the extension.
    /// </summary>
    [Fact]
    public void CheckFile_NamesTheFirstProblem()
    {
        Directory.CreateDirectory(_directory);
        var atBound = MakeFile("at-bound.png", ViewerBackdropImageRules.MaxFileBytes);
        var overBound = MakeFile("over-bound.jpg", ViewerBackdropImageRules.MaxFileBytes + 1);
        var gif = MakeFile("moving.gif", 16);
        var upper = MakeFile("UPPER.JPEG", 16);

        Assert.Equal(ViewerBackdropImageProblem.Missing,
            ViewerBackdropImageRules.CheckFile(Path.Combine(_directory, "gone.png")));
        Assert.Equal(ViewerBackdropImageProblem.Format, ViewerBackdropImageRules.CheckFile(gif));
        Assert.Equal(ViewerBackdropImageProblem.None, ViewerBackdropImageRules.CheckFile(atBound));
        Assert.Equal(ViewerBackdropImageProblem.TooLarge, ViewerBackdropImageRules.CheckFile(overBound));
        Assert.Equal(ViewerBackdropImageProblem.None, ViewerBackdropImageRules.CheckFile(upper));
    }

    /// <summary>
    ///     8,192 a side is taken, 8,193 is TooLarge on either side (fix list S3: the old 16,384 is refused), and an
    ///     empty side is Unreadable.
    /// </summary>
    [Fact]
    public void CheckDimensions_BoundsEachSide()
    {
        Assert.Equal(ViewerBackdropImageProblem.None, ViewerBackdropImageRules.CheckDimensions(8_192, 8_192));
        Assert.Equal(ViewerBackdropImageProblem.TooLarge, ViewerBackdropImageRules.CheckDimensions(8_193, 1));
        Assert.Equal(ViewerBackdropImageProblem.TooLarge, ViewerBackdropImageRules.CheckDimensions(1, 8_193));
        Assert.Equal(ViewerBackdropImageProblem.TooLarge, ViewerBackdropImageRules.CheckDimensions(16_384, 16_384));
        Assert.Equal(ViewerBackdropImageProblem.Unreadable, ViewerBackdropImageRules.CheckDimensions(0, 100));
    }

    /// <summary>
    ///     A picture whose long side is at most 2,048 keeps its size; a larger one is scaled to 2,048 on its long side
    ///     with its proportions kept; a thin one keeps a side of at least 1. Catches a bound on the short side or a
    ///     stretched picture.
    /// </summary>
    [Fact]
    public void TextureSize_BoundsTheLongSide()
    {
        Assert.Equal((2_048, 1_152), ViewerBackdropImageRules.TextureSize(2_048, 1_152));
        Assert.Equal((2_048, 1_152), ViewerBackdropImageRules.TextureSize(3_840, 2_160));
        Assert.Equal((1_536, 2_048), ViewerBackdropImageRules.TextureSize(3_000, 4_000));
        Assert.Equal((2_048, 1), ViewerBackdropImageRules.TextureSize(8_192, 2));
        Assert.Equal((640, 480), ViewerBackdropImageRules.TextureSize(640, 480));
    }

    /// <summary>
    ///     Fill, centered, cropped: a 16:9 picture in a square view shows its middle 9/16 across; a 9:16 picture in a
    ///     16:9 view shows its middle (9/16)^2 down; equal shapes show it all. Near miss: a fit that letterboxes (shows
    ///     more than 0..1) or crops from one side only.
    /// </summary>
    [Fact]
    public void FillCrop_CoversTheViewCenteredAndCropped()
    {
        AssertCrop(new Vector4(0.21875f, 0f, 0.78125f, 1f),
            ViewerBackdropImageRules.FillCrop(1_920, 1_080, 1_000, 1_000));
        var shown = 9f / 16f * (9f / 16f);
        AssertCrop(new Vector4(0f, (1f - shown) / 2f, 1f, (1f + shown) / 2f),
            ViewerBackdropImageRules.FillCrop(1_080, 1_920, 1_920, 1_080));
        AssertCrop(new Vector4(0f, 0f, 1f, 1f), ViewerBackdropImageRules.FillCrop(800, 600, 1_600, 1_200));
        AssertCrop(new Vector4(0f, 0f, 1f, 1f), ViewerBackdropImageRules.FillCrop(800, 600, 0, 1_200));
    }

    /// <summary>
    ///     The copy's name is "background-", sixteen lower-case hexadecimal digits and a taken extension in lower
    ///     case, and the reader takes exactly that. Near misses: fifteen or seventeen digits, upper case, a letter past
    ///     f, another or an upper-case extension, a second extension, a folder, a plain name.
    /// </summary>
    [Fact]
    public void StoredFileNames_AreExactlyTheAppsOwn()
    {
        var made = ViewerBackdropImageRules.NewStoredFileName("C:\\Pictures\\Tamriel.JPG", 0x0123456789ABCDEFUL);

        Assert.Equal("background-0123456789abcdef.jpg", made);
        Assert.True(ViewerBackdropImageRules.IsStoredFileName(made));
        foreach (var name in RefusedNames)
        {
            Assert.False(ViewerBackdropImageRules.IsStoredFileName(name), name);
        }

        Assert.False(ViewerBackdropImageRules.IsStoredFileName(null));
        Assert.Throws<ArgumentException>(() => ViewerBackdropImageRules.NewStoredFileName("a.gif", 1));
    }

    /// <summary>
    ///     Fix list S2: straight alpha is composed over the app's navy (26, 26, 46), opaque. Alpha 0 gives the navy
    ///     whatever color is stored under it; alpha 255 keeps the pixel; white at alpha 128 gives
    ///     (255 x 128 + n x 127 + 127) / 255 = 141, 141, 151. Near misses: the stored color showing under a
    ///     transparent pixel, alpha left below 255, a length that is not whole pixels.
    /// </summary>
    [Fact]
    public void ComposeOverNavy_ShowsTheNavyThroughTransparency()
    {
        byte[] pixels = [255, 0, 0, 0, 10, 20, 30, 255, 255, 255, 255, 128];

        ViewerBackdropImageRules.ComposeOverNavy(pixels);

        Assert.Equal(Navy, pixels[..4]);
        Assert.Equal(Opaque, pixels[4..8]);
        Assert.Equal(HalfWhite, pixels[8..]);
        Assert.Throws<ArgumentException>(() => ViewerBackdropImageRules.ComposeOverNavy(new byte[3]));
    }

    private static void AssertCrop(Vector4 expected, Vector4 actual)
    {
        Assert.Equal(expected.X, actual.X, 5);
        Assert.Equal(expected.Y, actual.Y, 5);
        Assert.Equal(expected.Z, actual.Z, 5);
        Assert.Equal(expected.W, actual.W, 5);
    }

    private string MakeFile(string name, long length)
    {
        var path = Path.Combine(_directory, name);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        stream.SetLength(length);
        return path;
    }
}
