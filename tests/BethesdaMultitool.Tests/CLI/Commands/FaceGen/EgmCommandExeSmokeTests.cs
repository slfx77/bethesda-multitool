using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.FaceGen;

/// <summary>
///     Runs <c>egm inspect</c> through the SHIPPED exe (see <see cref="CliExeRunner" />), under the runtimeconfig that
///     disables reflection-based JSON. The in-process tests call the command directly; only a child process sees the root
///     routing, the JSON-mode stdout contract and the exit codes the way a user does. The trimmed published CLI remains a
///     separate acceptance run.
/// </summary>
/// <remarks>Control: <see cref="CliExeRunner.AssertShippedJsonReflectionIsDisabled" />, applied before every run.</remarks>
public sealed class EgmCommandExeSmokeTests
{
    /// <summary>
    ///     <c>--data</c> alone writes exactly one JSON document that rebuilds the source bytes (an unknown basis key,
    ///     nonzero reserved bytes and a negative-zero scale included). Rejects an unregistered command (a usage error),
    ///     reflection-based JSON (which throws under this runtimeconfig) and any text before or after the document (the
    ///     parse would fail).
    /// </summary>
    /// <returns>A task that completes when the run has been checked.</returns>
    [Fact]
    public async Task DataJson_RunsUnderTheShippedRuntimeConfig_AndRebuildsTheSource()
    {
        CliExeRunner.AssertShippedJsonReflectionIsDisabled();
        using var directory = CliExeRunner.CreateTempDirectory();
        var bytes = EgmFixture.Create(uint.MaxValue);
        bytes[24] = 0xA5;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(64), 0x80000000);
        var path = Path.Combine(directory.Path, "source.egm");
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        var result = await CliExeRunner.RunAsync(["egm", "inspect", path, "--data"],
            TestContext.Current.CancellationToken, workingDirectory: directory.Path);

        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.DoesNotContain("Reflection-based serialization", result.StandardError, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(result.StandardOutput);
        Assert.Equal("bethesda-multitool/egm-inspection", json.RootElement.GetProperty("schema").GetString());
        Assert.Equal(bytes, EgmInspectionRebuilder.Rebuild(json.RootElement));
    }

    /// <summary>
    ///     A truncated file exits 1 with the command's own diagnostic on stderr and nothing on stdout. Rejects a failure
    ///     that escapes as an unhandled exception, and a partial document written before validation.
    /// </summary>
    /// <returns>A task that completes when the run has been checked.</returns>
    [Fact]
    public async Task TruncatedSource_ExitsOneWithOnlyADiagnostic()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "truncated.egm");
        await File.WriteAllBytesAsync(path, EgmFixture.Create()[..^1], TestContext.Current.CancellationToken);

        var result = await CliExeRunner.RunAsync(["egm", "inspect", path, "--json"],
            TestContext.Current.CancellationToken, workingDirectory: directory.Path);

        Assert.True(result.ExitCode == 1, result.Describe());
        Assert.True(result.StandardOutput.Length == 0, result.Describe());
        Assert.Contains("EGM inspection failed:", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--data</c> without an input is a usage error whose diagnostics and help go to stderr, because <c>--data</c>
    ///     marks stdout as a JSON document. Rejects a host that does not treat <c>inspect --data</c> as a JSON request: it
    ///     would print the parse-error help to stdout.
    /// </summary>
    /// <returns>A task that completes when the run has been checked.</returns>
    [Fact]
    public async Task DataWithoutInput_IsAUsageErrorKeptOffStdout()
    {
        using var directory = CliExeRunner.CreateTempDirectory();

        var result = await CliExeRunner.RunAsync(["egm", "inspect", "--data"],
            TestContext.Current.CancellationToken, workingDirectory: directory.Path);

        Assert.True(result.ExitCode != 0, result.Describe());
        Assert.True(result.StandardOutput.Length == 0, result.Describe());
        Assert.False(string.IsNullOrWhiteSpace(result.StandardError), result.Describe());
    }
}
