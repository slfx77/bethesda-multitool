using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>render classic-world-compare</c> through the SHIPPED exe (<see cref="CliExeRunner" />): the trimmed exe disables
///     reflection-based JSON, so only a run under its own runtimeconfig shows the receipt reader and the report writer
///     need none. The portable build runs the comparer; only the capture itself needs the Windows build.
/// </summary>
public sealed class ClassicWorldCaptureCompareExeTests
{
    private const int Width = 32;
    private const int Height = 16;

    [Fact]
    public async Task TheTrimmedExeComparesAndWritesItsReport()
    {
        CliExeRunner.AssertShippedJsonReflectionIsDisabled();
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, "accepted", image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, "candidate", image, Width, Height);
        var mirrored = ClassicCaptureTestData.WriteCapture(directory.Path, "mirrored",
            ClassicCaptureTestData.Mirror(image, Width, Height), Width, Height);
        var lit = ClassicCaptureTestData.WriteCapture(directory.Path, "lit", image, Width, Height,
            static receipt =>
            {
                receipt.ProgrammedMaterials = 1;
                receipt.Environments = [("bmt.redguard.scape/0123456789abcdef", new string('d', 64), "default")];
            });
        var report = Path.Combine(directory.Path, "report.json");
        var cancellationToken = TestContext.Current.CancellationToken;

        var pass = await CliExeRunner.RunAsync(
            ["render", "classic-world-compare", accepted, candidate, "--report", report], cancellationToken,
            workingDirectory: directory.Path);
        var fail = await CliExeRunner.RunAsync(["render", "classic-world-compare", accepted, mirrored],
            cancellationToken, workingDirectory: directory.Path);
        // The paletteLight object is read by the trimmed exe as well (receipt v2): a lit candidate refuses.
        var refused = await CliExeRunner.RunAsync(["render", "classic-world-compare", accepted, lit],
            cancellationToken, workingDirectory: directory.Path);

        Assert.True(pass.ExitCode == ClassicWorldCaptureCompareCommand.PassExitCode, pass.Describe());
        Assert.DoesNotContain("Reflection-based serialization", pass.StandardError, StringComparison.Ordinal);
        Assert.StartsWith("pass (exact)", pass.StandardOutput, StringComparison.Ordinal);
        using (var document = JsonDocument.Parse(await File.ReadAllBytesAsync(report, cancellationToken)))
        {
            Assert.Equal(ClassicCaptureComparisonReport.Schema, document.RootElement.GetProperty("schema").GetString());
            Assert.True(document.RootElement.GetProperty("control").GetProperty("discriminates").GetBoolean());
        }

        Assert.True(fail.ExitCode == ClassicWorldCaptureCompareCommand.FailExitCode, fail.Describe());
        Assert.True(refused.ExitCode == ClassicWorldCaptureCompareCommand.RefusedExitCode, refused.Describe());
        Assert.DoesNotContain("Reflection-based serialization", refused.StandardError, StringComparison.Ordinal);
    }
}
