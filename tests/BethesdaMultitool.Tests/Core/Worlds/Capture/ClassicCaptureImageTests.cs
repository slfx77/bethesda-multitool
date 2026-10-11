using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Loads captures from disk as the CLI does: the PNG (written by the repository's encoder, read back through the
///     repository's decoder) and the receipt beside it. The decoded pixels hash to the digest the receipt records, a PNG
///     whose bytes no longer match its receipt is refused even when it decodes to the same pixels, and a capture without
///     its receipt is an error.
/// </summary>
public sealed class ClassicCaptureImageTests
{
    private const int Width = 24;
    private const int Height = 12;
    private const string Name = "start";

    [Fact]
    public async Task ALoadedCaptureDecodesToThePixelsItsReceiptRecords()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rgba = ClassicCaptureTestData.Gradient(Width, Height);
        var png = ClassicCaptureTestData.WriteCapture(directory.Path, Name, rgba, Width, Height);

        var image = await ClassicCaptureImage.LoadAsync(png, TestContext.Current.CancellationToken);

        Assert.Equal(Width, image.Width);
        Assert.Equal(Height, image.Height);
        Assert.Equal(rgba, image.Rgba.ToArray());
        Assert.Equal(ClassicCaptureTestData.Sha256(rgba), image.RgbaSha256);
        Assert.Equal(image.Receipt.PngSha256, image.PngSha256);
        var comparison = ClassicCaptureComparer.Compare(image, image, ClassicCaptureTolerance.Gate);
        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.True(comparison.Exact);
    }

    /// <summary>One byte appended after IEND changes the file but not the pixels: the PNG digest no longer matches.</summary>
    [Fact]
    public async Task APngThatNoLongerMatchesItsReceiptIsRefused()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rgba = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, "accepted", rgba, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, "candidate", rgba, Width, Height);
        await File.AppendAllTextAsync(candidate, "x", TestContext.Current.CancellationToken);

        var comparison = ClassicCaptureComparer.Compare(
            await ClassicCaptureImage.LoadAsync(accepted, TestContext.Current.CancellationToken),
            await ClassicCaptureImage.LoadAsync(candidate, TestContext.Current.CancellationToken),
            ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal("candidate.output.pngSha256", refusal.Field);
    }

    [Fact]
    public async Task ACaptureWithoutItsReceiptIsAnError()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rgba = ClassicCaptureTestData.Gradient(Width, Height);
        var png = ClassicCaptureTestData.WriteCapture(directory.Path, Name, rgba, Width, Height);
        File.Delete(ClassicCaptureImage.ReceiptPathFor(png));

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            ClassicCaptureImage.LoadAsync(png, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFileThatIsNotAPngIsRefusedAsData()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var rgba = ClassicCaptureTestData.Gradient(Width, Height);
        var png = ClassicCaptureTestData.WriteCapture(directory.Path, Name, rgba, Width, Height);
        await File.WriteAllTextAsync(png, "not a png", TestContext.Current.CancellationToken);

        var failure = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ClassicCaptureImage.LoadAsync(png, TestContext.Current.CancellationToken));

        Assert.Contains("not a PNG", failure.Message, StringComparison.Ordinal);
    }
}
