using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>render classic-world-compare</c> in process: its surface, its registration beside <c>classic-world</c>, and the
///     exit code of every verdict (0 pass, 4 fail, 2 refused, 1 error) on synthetic captures written to disk, with a report
///     that is written once and never overwritten.
/// </summary>
public sealed class ClassicWorldCaptureCompareCommandTests
{
    private const int Width = 32;
    private const int Height = 16;
    private const string AcceptedName = "accepted";
    private const string CandidateName = "candidate";
    private const string ReportName = "report.json";

    [Fact]
    public void CommandParsesTheDocumentedSurface()
    {
        var command = ClassicWorldCaptureCompareCommand.Create();

        Assert.Equal("classic-world-compare", command.Name);
        Assert.Equal(2, command.Arguments.Count);
        var parsed = command.Parse("accepted.png candidate.png --report report.json");
        Assert.Empty(parsed.Errors);
        var report = Assert.IsType<Option<string?>>(command.Options.Single(option => option.Name == "--report"));
        Assert.Equal("report.json", parsed.GetValue(report));
        Assert.NotEmpty(command.Parse("accepted.png").Errors);
    }

    [Fact]
    public void RenderCommandRegistersTheComparerBesideTheCapture()
    {
        var render = RenderCommand.Create();

        Assert.Contains(render.Subcommands, command => command.Name == "classic-world-compare");
        Assert.Contains(render.Subcommands, command => command.Name == "classic-world");
    }

    [Fact]
    public async Task AnIdenticalCapturePassesAndItsReportIsWrittenOnce()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName, image, Width, Height);
        var report = Path.Combine(directory.Path, ReportName);

        Assert.Equal(ClassicWorldCaptureCompareCommand.PassExitCode, await InvokeAsync(accepted, candidate, report));
        var written = await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken);
        using (var document = JsonDocument.Parse(written))
        {
            Assert.Equal("pass", document.RootElement.GetProperty("verdict").GetString());
            Assert.True(document.RootElement.GetProperty("exact").GetBoolean());
        }

        Assert.Equal(ClassicWorldCaptureCompareCommand.ErrorExitCode, await InvokeAsync(accepted, candidate, report));
        Assert.Equal(written, await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AMirroredCaptureFailsWithExitFour()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName,
            ClassicCaptureTestData.Mirror(image, Width, Height), Width, Height);

        Assert.Equal(ClassicWorldCaptureCompareCommand.FailExitCode, await InvokeAsync(accepted, candidate, null));
    }

    [Fact]
    public async Task ADifferingInputRefusesWithExitTwoAndTheReportNamesIt()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName, image, Width, Height,
            receipt => receipt.InputSha256 = new string('b', 64));
        var report = Path.Combine(directory.Path, ReportName);

        Assert.Equal(ClassicWorldCaptureCompareCommand.RefusedExitCode, await InvokeAsync(accepted, candidate, report));
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(report,
            TestContext.Current.CancellationToken));
        var refusal = Assert.Single(document.RootElement.GetProperty("refusals").EnumerateArray());
        Assert.Equal("inputs[0].sha256", refusal.GetProperty("field").GetString());
    }

    /// <summary>
    ///     A candidate that draws palette light programs against an accepted capture from before them (a v1 receipt of the
    ///     same pixels) refuses with category lighting, naming the revision and the environments, so a re-lit world is
    ///     accepted again instead of compared; the same v1 baseline against an unlit v2 candidate still passes.
    /// </summary>
    [Fact]
    public async Task ALitCandidateAgainstAnUnlitBaselineRefusesWithExitTwo()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height,
            static receipt =>
            {
                receipt.Schema = ClassicCaptureReceipt.SchemaV1;
                receipt.ProgrammedMaterials = null;
            });
        var lit = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName, image, Width, Height,
            static receipt =>
            {
                receipt.ProgrammedMaterials = 2;
                receipt.Environments = [("bmt.redguard.scape/0123456789abcdef", new string('d', 64), "default")];
            });
        var unlit = ClassicCaptureTestData.WriteCapture(directory.Path, "unlit", image, Width, Height);
        var report = Path.Combine(directory.Path, ReportName);

        Assert.Equal(ClassicWorldCaptureCompareCommand.RefusedExitCode, await InvokeAsync(accepted, lit, report));
        using (var document = JsonDocument.Parse(await File.ReadAllBytesAsync(report,
                   TestContext.Current.CancellationToken)))
        {
            var refusals = document.RootElement.GetProperty("refusals").EnumerateArray().ToArray();
            Assert.Equal(new[] { "paletteLight.programRevision", "paletteLight.environments" },
                refusals.Select(static refusal => refusal.GetProperty("field").GetString()!));
            Assert.All(refusals,
                static refusal => Assert.Equal("lighting", refusal.GetProperty("category").GetString()));
        }

        Assert.Equal(ClassicWorldCaptureCompareCommand.PassExitCode, await InvokeAsync(accepted, unlit, null));
    }

    /// <summary>A replay policy mismatch refuses before an identical-pixel result can be accepted as parity.</summary>
    [Fact]
    public async Task DifferingFramingRefusesWithExitTwoAndNamesTheRequest()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName, image, Width, Height,
            static receipt => receipt.PreferredAspectRatio = 2);
        var report = Path.Combine(directory.Path, ReportName);
        Assert.Equal(ClassicWorldCaptureCompareCommand.RefusedExitCode, await InvokeAsync(accepted, candidate, report));
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken));
        Assert.True(document.RootElement.GetProperty("exact").GetBoolean());
        var refusals = document.RootElement.GetProperty("refusals").EnumerateArray().ToArray();
        Assert.Contains(refusals, static refusal =>
            refusal.GetProperty("field").GetString() == ClassicCaptureReceipt.FramingPolicyPath &&
            refusal.GetProperty("category").GetString() == "request");
    }

    [Fact]
    public async Task AMissingReceiptIsAnErrorWithExitOne()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.WriteCapture(directory.Path, AcceptedName, image, Width, Height);
        var candidate = ClassicCaptureTestData.WriteCapture(directory.Path, CandidateName, image, Width, Height);
        File.Delete(ClassicCaptureImage.ReceiptPathFor(candidate));
        var report = Path.Combine(directory.Path, ReportName);

        Assert.Equal(ClassicWorldCaptureCompareCommand.ErrorExitCode, await InvokeAsync(accepted, candidate, report));
        Assert.False(File.Exists(report));
    }

    private static Task<int> InvokeAsync(string accepted, string candidate, string? report)
    {
        string[] arguments = report is null ? [accepted, candidate] : [accepted, candidate, "--report", report];
        return ClassicWorldCaptureCompareCommand.Create().Parse(arguments)
            .InvokeAsync(cancellationToken: TestContext.Current.CancellationToken);
    }
}
