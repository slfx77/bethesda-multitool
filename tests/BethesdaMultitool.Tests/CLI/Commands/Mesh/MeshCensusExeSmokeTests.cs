using System.Text.Json;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     Runs <c>mesh census --json</c> through the SHIPPED exe (see <see cref="CliExeRunner" />): the census document is
///     written by hand with <c>Utf8JsonWriter</c> because the trimmed CLI disables reflection-based serialization, and
///     only a run under the exe's own runtimeconfig can see a regression there. The inputs are a NIF header the reader
///     declines (an identity outside its keys) and a non-model neighbor, so the run exercises the files, keys, cover
///     (a declined control) and vocabulary sections without asking the host's memory gate to admit a read.
/// </summary>
/// <remarks>Control: <see cref="CliExeRunner.AssertShippedJsonReflectionIsDisabled" />, applied before every run.</remarks>
public sealed class MeshCensusExeSmokeTests
{
    [Fact]
    public async Task Json_RunsUnderTheShippedRuntimeConfig_AndStdoutIsOneDocument()
    {
        CliExeRunner.AssertShippedJsonReflectionIsDisabled();
        using var directory = CliExeRunner.CreateTempDirectory();
        var models = Path.Combine(directory.Path, "models");
        Directory.CreateDirectory(models);
        await File.WriteAllBytesAsync(Path.Combine(models, "declined.nif"),
            NifModelTestSupport.IdentityPrefix("Gamebryo File Format, Version 20.2.0.7", 0x14020007, false, 11, 1, 99),
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(models, "notes.txt"), "not a model",
            TestContext.Current.CancellationToken);

        var result = await CliExeRunner.RunAsync(["--plain", "mesh", "census", models, "--json"],
            TestContext.Current.CancellationToken, workingDirectory: directory.Path);

        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.DoesNotContain("Reflection-based serialization", result.StandardError, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(result.StandardOutput);
        var root = json.RootElement;
        Assert.Equal("multitool.mesh-census/1", root.GetProperty("schema").GetString());
        var verdicts = root.GetProperty("files").EnumerateArray()
            .Select(static file => file.GetProperty("verdict").GetString()).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["NotAModel", "Unsupported"], verdicts);
        var cover = Assert.Single(root.GetProperty("cover").GetProperty("keys").EnumerateArray().ToList());
        Assert.Equal("20.2.0.7/uv11/bs99/LE", cover.GetProperty("key").GetString());
        Assert.Equal("declined-control",
            Assert.Single(cover.GetProperty("files").EnumerateArray().ToList()).GetProperty("role").GetString());
        Assert.True(root.GetProperty("vocabulary").GetProperty("bmt.nif").GetProperty("absent").GetArrayLength() > 0);
    }
}
